using System.Collections.Concurrent;
using LoadTester.Api.Clients;
using LoadTester.Api.Models;

namespace LoadTester.Api.Services.Engine;

/// <summary>Counters for a window of time. All recording is lock-free.</summary>
internal sealed class MetricsWindow
{
    private static readonly int ErrorKindCount = Enum.GetValues<HttpErrorKind>().Length;

    public readonly LatencyHistogram Latency = new();
    public readonly long[] StatusCodes = new long[600];
    public readonly long[] Errors = new long[ErrorKindCount];
    public long Sent;
    public long Completed;
    public long Succeeded;
    public long Failed;
    public long Dropped;
    public long BytesReceived;

    public void Record(HttpCallResult result, long latencyMicros)
    {
        Interlocked.Increment(ref Completed);
        Interlocked.Add(ref BytesReceived, result.BytesReceived);
        Latency.Record(latencyMicros);

        if (result.Error != HttpErrorKind.None)
        {
            Interlocked.Increment(ref Errors[(int)result.Error]);
            Interlocked.Increment(ref Failed);
            return;
        }

        if (result.StatusCode is { } code and >= 0 and < 600)
            Interlocked.Increment(ref StatusCodes[code]);

        if (result.IsSuccessStatus) Interlocked.Increment(ref Succeeded);
        else Interlocked.Increment(ref Failed);
    }

    public Dictionary<string, long> StatusCodeMap()
    {
        var map = new Dictionary<string, long>();
        for (int i = 0; i < StatusCodes.Length; i++)
        {
            long c = Interlocked.Read(ref StatusCodes[i]);
            if (c > 0) map[i.ToString()] = c;
        }
        return map;
    }

    public Dictionary<string, long> ErrorMap()
    {
        var map = new Dictionary<string, long>();
        for (int i = 0; i < Errors.Length; i++)
        {
            long c = Interlocked.Read(ref Errors[i]);
            if (c > 0) map[((HttpErrorKind)i).ToString()] = c;
        }
        return map;
    }
}

/// <summary>
/// Metrics for one run: a per-second window that is swapped on every snapshot,
/// plus a cumulative window for the whole run.
/// </summary>
internal sealed class RunMetrics
{
    private const int MaxDistinctErrorSamples = 25;

    private MetricsWindow _interval = new();
    private readonly MetricsWindow _total = new();
    private readonly ConcurrentDictionary<(string Kind, string Message), long> _errorSamples = new();

    public MetricsWindow Total => _total;

    public void RecordSent()
    {
        Interlocked.Increment(ref Volatile.Read(ref _interval).Sent);
        Interlocked.Increment(ref _total.Sent);
    }

    public void RecordDropped()
    {
        Interlocked.Increment(ref Volatile.Read(ref _interval).Dropped);
        Interlocked.Increment(ref _total.Dropped);
    }

    public void RecordResult(HttpCallResult result, long latencyMicros)
    {
        Volatile.Read(ref _interval).Record(result, latencyMicros);
        _total.Record(result, latencyMicros);

        if (result.Error != HttpErrorKind.None || !result.IsSuccessStatus)
        {
            var kind = result.Error != HttpErrorKind.None ? result.Error.ToString() : "HttpStatus";
            var message = result.Error != HttpErrorKind.None
                ? result.ErrorMessage ?? kind
                : $"HTTP {result.StatusCode} {result.ReasonPhrase}";
            var key = (kind, message.Length > 300 ? message[..300] : message);

            if (_errorSamples.ContainsKey(key) || _errorSamples.Count < MaxDistinctErrorSamples)
                _errorSamples.AddOrUpdate(key, 1, static (_, c) => c + 1);
        }
    }

    /// <summary>Closes the current one-second window and returns its snapshot.</summary>
    public MetricsSnapshot TakeSnapshot(int second, double targetRps, int inFlight)
    {
        var window = Interlocked.Exchange(ref _interval, new MetricsWindow());
        return new MetricsSnapshot
        {
            Second = second,
            Timestamp = DateTimeOffset.UtcNow,
            TargetRps = Math.Round(targetRps, 2),
            Sent = Interlocked.Read(ref window.Sent),
            Completed = Interlocked.Read(ref window.Completed),
            Succeeded = Interlocked.Read(ref window.Succeeded),
            Failed = Interlocked.Read(ref window.Failed),
            Dropped = Interlocked.Read(ref window.Dropped),
            InFlight = inFlight,
            BytesReceived = Interlocked.Read(ref window.BytesReceived),
            Latency = window.Latency.ToStats(),
            StatusCodes = window.StatusCodeMap(),
            Errors = window.ErrorMap()
        };
    }

    public RunSummary BuildSummary(double durationSeconds)
    {
        long completed = Interlocked.Read(ref _total.Completed);
        long succeeded = Interlocked.Read(ref _total.Succeeded);
        return new RunSummary
        {
            DurationSeconds = Math.Round(durationSeconds, 3),
            TotalSent = Interlocked.Read(ref _total.Sent),
            Completed = completed,
            Succeeded = succeeded,
            Failed = Interlocked.Read(ref _total.Failed),
            Dropped = Interlocked.Read(ref _total.Dropped),
            AchievedRps = durationSeconds > 0 ? Math.Round(completed / durationSeconds, 2) : 0,
            SuccessRatePercent = completed > 0 ? Math.Round(succeeded * 100.0 / completed, 2) : 0,
            BytesReceived = Interlocked.Read(ref _total.BytesReceived),
            Latency = _total.Latency.ToStats(),
            StatusCodes = _total.StatusCodeMap(),
            Errors = _total.ErrorMap(),
            ErrorSamples = _errorSamples
                .OrderByDescending(e => e.Value)
                .Select(e => new ErrorSample { Kind = e.Key.Kind, Message = e.Key.Message, Count = e.Value })
                .ToList()
        };
    }
}
