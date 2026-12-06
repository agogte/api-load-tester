using System.Diagnostics;
using LoadTester.Api.Clients;
using LoadTester.Api.Models;
using LoadTester.Api.Services.Auth;

namespace LoadTester.Api.Services.Engine;

/// <summary>Drives a single run: schedules requests, collects metrics, publishes snapshots.</summary>
internal sealed class LoadRunner(
    LoadRun run,
    RequestTemplate template,
    IAuthApplier auth,
    IHttpApiClient client,
    IRunNotifier notifier,
    ILogger logger)
{
    private static readonly TimeSpan DrainGrace = TimeSpan.FromSeconds(2);

    private readonly LoadSchedule _schedule = new(run.Load.RatePerSecond, run.Load.DurationSeconds, run.Load.RampUpSeconds);
    private readonly CancellationTokenSource _abortCts = new();
    private long _start;

    public async Task RunAsync()
    {
        using var snapshotsDone = new CancellationTokenSource();
        Task snapshotLoop = Task.CompletedTask;
        try
        {
            _start = Stopwatch.GetTimestamp();
            run.MarkRunning(_start);
            await notifier.StatusChangedAsync(run);
            snapshotLoop = SnapshotLoopAsync(snapshotsDone.Token);

            await ScheduleAsync(run.StopCts.Token);
            run.MarkSendingDone(Stopwatch.GetTimestamp());

            run.MarkStopping();
            await notifier.StatusChangedAsync(run);
            await DrainAsync();

            snapshotsDone.Cancel();
            await snapshotLoop;
            PublishFinalSnapshot();

            run.Finish(run.StopRequested ? RunStatus.Cancelled : RunStatus.Completed);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Run {RunId} failed", run.Id);
            snapshotsDone.Cancel();
            _abortCts.Cancel();
            try { await snapshotLoop; } catch { /* already failing */ }
            run.Finish(RunStatus.Failed, ex.Message);
        }
        finally
        {
            client.Dispose();
            _abortCts.Dispose();
        }

        logger.LogInformation("Run {RunId} {Status}: {Completed} completed, {Failed} failed, {Dropped} dropped",
            run.Id, run.Status, run.FinalSummary?.Completed, run.FinalSummary?.Failed, run.FinalSummary?.Dropped);
        await notifier.StatusChangedAsync(run);
        await notifier.CompletedAsync(run);
    }

    /// <summary>Sends requests on the open-loop schedule until the duration ends or a stop is requested.</summary>
    private async Task ScheduleAsync(CancellationToken stop)
    {
        long scheduled = 0;
        long total = _schedule.TotalRequests;
        int maxConcurrency = run.Load.MaxConcurrency;

        while (!stop.IsCancellationRequested && scheduled < total)
        {
            double t = Stopwatch.GetElapsedTime(_start).TotalSeconds;

            // Past the end, flush anything still owed from the last tick so the total is exact.
            long due = t >= _schedule.DurationSeconds ? total : _schedule.DueAt(t);
            while (scheduled < due)
            {
                scheduled++;
                long intended = _start + (long)(_schedule.TimeOf(scheduled - 1) * Stopwatch.Frequency);

                if (run.InFlight >= maxConcurrency)
                {
                    run.Metrics.RecordDropped();
                    continue;
                }

                run.IncrementInFlight();
                run.Metrics.RecordSent();
                _ = Task.Run(() => ExecuteAsync(intended));
            }

            if (scheduled >= total) break;
            try { await Task.Delay(1, stop); }
            catch (OperationCanceledException) { break; }
        }
    }

    private async Task ExecuteAsync(long intendedTimestamp)
    {
        HttpCallResult result;
        try
        {
            using var message = template.CreateMessage();
            await auth.ApplyAsync(message, _abortCts.Token);
            result = await client.SendAsync(message, HttpCallOptions.Discard, _abortCts.Token);
        }
        catch (ApiClientException ex)
        {
            result = new HttpCallResult { Error = HttpErrorKind.AuthError, ErrorMessage = ex.Message };
        }
        catch (OperationCanceledException)
        {
            result = new HttpCallResult { Error = HttpErrorKind.Cancelled, ErrorMessage = "Aborted at end of run" };
        }
        catch (Exception ex)
        {
            result = new HttpCallResult { Error = HttpErrorKind.Unknown, ErrorMessage = ex.Message };
        }

        try
        {
            // Latency is measured from when the request *should* have been sent, so
            // scheduling delays show up instead of hiding (coordinated omission).
            long micros = (Stopwatch.GetTimestamp() - intendedTimestamp) * 1_000_000 / Stopwatch.Frequency;
            run.Metrics.RecordResult(result, micros);
        }
        finally
        {
            run.DecrementInFlight();
        }
    }

    /// <summary>Waits for in-flight requests, then aborts whatever is left.</summary>
    private async Task DrainAsync()
    {
        var deadline = Stopwatch.GetTimestamp() + (long)((run.Load.TimeoutSeconds + DrainGrace.TotalSeconds) * Stopwatch.Frequency);
        while (run.InFlight > 0 && Stopwatch.GetTimestamp() < deadline)
            await Task.Delay(20);

        if (run.InFlight > 0)
        {
            logger.LogWarning("Run {RunId}: aborting {Count} requests still in flight", run.Id, run.InFlight);
            _abortCts.Cancel();
            var abortDeadline = Stopwatch.GetTimestamp() + (long)(DrainGrace.TotalSeconds * Stopwatch.Frequency);
            while (run.InFlight > 0 && Stopwatch.GetTimestamp() < abortDeadline)
                await Task.Delay(20);
        }
    }

    private async Task SnapshotLoopAsync(CancellationToken done)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        int second = 0;
        try
        {
            while (await timer.WaitForNextTickAsync(done))
            {
                second++;
                var snapshot = run.Metrics.TakeSnapshot(second, _schedule.RateAt(second - 0.5), run.InFlight);
                run.AddSnapshot(snapshot);
                await notifier.SnapshotAsync(run.Id, snapshot);
            }
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>Publishes the partial last second, if anything happened in it.</summary>
    private void PublishFinalSnapshot()
    {
        int second = run.Snapshots.Count + 1;
        var snapshot = run.Metrics.TakeSnapshot(second, _schedule.RateAt(second - 0.5), run.InFlight);
        if (snapshot.Sent + snapshot.Completed + snapshot.Dropped == 0) return;
        run.AddSnapshot(snapshot);
        _ = notifier.SnapshotAsync(run.Id, snapshot);
    }
}
