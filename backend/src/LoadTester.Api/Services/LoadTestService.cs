using LoadTester.Api.Clients;
using LoadTester.Api.Infrastructure;
using LoadTester.Api.Models;
using LoadTester.Api.Services.Auth;
using LoadTester.Api.Services.Engine;

namespace LoadTester.Api.Services;

public interface ILoadTestService
{
    /// <summary>Starts a run in the background and returns it once it's registered.</summary>
    Task<LoadRun> StartAsync(string name, RequestSpec request, LoadProfile load, RequestTemplate template, CancellationToken ct);

    /// <summary>Requests a graceful stop: no new requests, in-flight ones finish.</summary>
    void Stop(LoadRun run);

    /// <summary>Stops every active run (used on shutdown).</summary>
    Task StopAllAsync();
}

public sealed class LoadTestService(
    IHttpApiClientFactory clientFactory,
    IAuthService authService,
    IRunRegistry registry,
    IRunNotifier notifier,
    ILoggerFactory loggerFactory) : ILoadTestService
{
    private readonly ILogger _logger = loggerFactory.CreateLogger<LoadTestService>();

    public async Task<LoadRun> StartAsync(string name, RequestSpec request, LoadProfile load, RequestTemplate template, CancellationToken ct)
    {
        if (registry.Active is { } busy)
            throw new ConflictException($"Run '{busy.Name}' ({busy.Id}) is still active. Stop it or wait for it to finish.");

        var client = clientFactory.Create(HttpClientSettings.From(load));
        try
        {
            var auth = await authService.CreateApplierAsync(request.Auth, client, ct);
            var run = new LoadRun(name, request, load);

            if (!registry.TryAdd(run, out var active))
                throw new ConflictException($"Run '{active!.Name}' ({active.Id}) is still active. Stop it or wait for it to finish.");

            _logger.LogInformation("Starting run {RunId} '{Name}': {Method} {Url} at {Rate} req/s for {Duration}s",
                run.Id, name, template.Method, template.Uri, load.RatePerSecond, load.DurationSeconds);

            var runner = new LoadRunner(run, template, auth, client, notifier, loggerFactory.CreateLogger<LoadRunner>());
            run.Completion = Task.Run(runner.RunAsync, CancellationToken.None);
            return run;
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    public void Stop(LoadRun run)
    {
        if (!run.IsActive) return;
        _logger.LogInformation("Stop requested for run {RunId}", run.Id);
        run.StopCts.Cancel();
    }

    public async Task StopAllAsync()
    {
        var active = registry.List().Where(r => r.IsActive).ToList();
        foreach (var run in active)
            Stop(run);
        await Task.WhenAny(Task.WhenAll(active.Select(r => r.Completion)), Task.Delay(TimeSpan.FromSeconds(10)));
    }
}
