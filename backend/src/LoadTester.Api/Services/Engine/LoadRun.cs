using System.Diagnostics;
using LoadTester.Api.Models;

namespace LoadTester.Api.Services.Engine;

/// <summary>In-memory state of one run. Lives in <see cref="IRunRegistry"/>.</summary>
public sealed class LoadRun
{
    private readonly object _lock = new();
    private readonly List<MetricsSnapshot> _snapshots = [];
    private int _inFlight;
    private long _startTimestamp;
    private long _endTimestamp;

    public LoadRun(string name, RequestSpec request, LoadProfile load)
    {
        Name = name;
        Request = request;
        MaskedRequest = SecretMasker.Mask(request);
        Load = load;
    }

    public Guid Id { get; } = Guid.NewGuid();
    public string Name { get; }

    /// <summary>The request as submitted, secrets included. Never returned from the API.</summary>
    internal RequestSpec Request { get; }
    public RequestSpec MaskedRequest { get; }
    public LoadProfile Load { get; }

    public RunStatus Status { get; private set; } = RunStatus.Pending;
    public string? FailureReason { get; private set; }
    public DateTimeOffset StartedAt { get; private set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? EndedAt { get; private set; }

    internal RunMetrics Metrics { get; } = new();
    internal CancellationTokenSource StopCts { get; } = new();
    internal Task Completion { get; set; } = Task.CompletedTask;

    /// <summary>Final totals, set when the run ends.</summary>
    public RunSummary? FinalSummary { get; private set; }

    public bool IsActive => Status is RunStatus.Pending or RunStatus.Running or RunStatus.Stopping;
    public bool StopRequested => StopCts.IsCancellationRequested;
    public int InFlight => Volatile.Read(ref _inFlight);

    public double ElapsedSeconds
    {
        get
        {
            var start = Interlocked.Read(ref _startTimestamp);
            if (start == 0) return 0;
            var end = Interlocked.Read(ref _endTimestamp);
            return Stopwatch.GetElapsedTime(start, end == 0 ? Stopwatch.GetTimestamp() : end).TotalSeconds;
        }
    }

    public IReadOnlyList<MetricsSnapshot> Snapshots
    {
        get { lock (_lock) return _snapshots.ToList(); }
    }

    public MetricsSnapshot? LatestSnapshot
    {
        get { lock (_lock) return _snapshots.Count > 0 ? _snapshots[^1] : null; }
    }

    /// <summary>Totals so far, or the final summary once ended.</summary>
    public RunSummary CurrentSummary() => FinalSummary ?? Metrics.BuildSummary(ElapsedSeconds);

    internal int IncrementInFlight() => Interlocked.Increment(ref _inFlight);
    internal int DecrementInFlight() => Interlocked.Decrement(ref _inFlight);

    internal void AddSnapshot(MetricsSnapshot snapshot)
    {
        lock (_lock) _snapshots.Add(snapshot);
    }

    internal void MarkRunning(long startTimestamp)
    {
        Interlocked.Exchange(ref _startTimestamp, startTimestamp);
        StartedAt = DateTimeOffset.UtcNow;
        Status = RunStatus.Running;
    }

    internal void MarkStopping() => Status = RunStatus.Stopping;

    /// <summary>Marks the end of the send phase; achieved RPS is measured over this window.</summary>
    internal void MarkSendingDone(long endTimestamp) => Interlocked.Exchange(ref _endTimestamp, endTimestamp);

    internal void Finish(RunStatus status, string? failureReason = null)
    {
        if (Interlocked.Read(ref _endTimestamp) == 0)
            MarkSendingDone(Stopwatch.GetTimestamp());
        FinalSummary = Metrics.BuildSummary(ElapsedSeconds);
        FailureReason = failureReason;
        EndedAt = DateTimeOffset.UtcNow;
        Status = status;
    }
}
