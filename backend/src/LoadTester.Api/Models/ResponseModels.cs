namespace LoadTester.Api.Models;

public enum RunStatus
{
    Pending,
    Running,
    Stopping,
    Completed,
    Cancelled,
    Failed
}

public sealed class LatencyStats
{
    public double MinMs { get; init; }
    public double MeanMs { get; init; }
    public double P50Ms { get; init; }
    public double P75Ms { get; init; }
    public double P90Ms { get; init; }
    public double P95Ms { get; init; }
    public double P99Ms { get; init; }
    public double P999Ms { get; init; }
    public double MaxMs { get; init; }
}

/// <summary>Metrics for one second of a run.</summary>
public sealed class MetricsSnapshot
{
    /// <summary>Second since run start (1-based).</summary>
    public int Second { get; init; }
    public DateTimeOffset Timestamp { get; init; }

    public double TargetRps { get; init; }
    public long Sent { get; init; }
    public long Completed { get; init; }
    public long Succeeded { get; init; }
    public long Failed { get; init; }
    public long Dropped { get; init; }
    public int InFlight { get; init; }
    public long BytesReceived { get; init; }

    public LatencyStats Latency { get; init; } = new();
    public Dictionary<string, long> StatusCodes { get; init; } = [];
    public Dictionary<string, long> Errors { get; init; } = [];
}

public sealed class ErrorSample
{
    public string Kind { get; init; } = "";
    public string Message { get; init; } = "";
    public long Count { get; init; }
}

/// <summary>Totals for the whole run.</summary>
public sealed class RunSummary
{
    public double DurationSeconds { get; init; }
    public long TotalSent { get; init; }
    public long Completed { get; init; }
    public long Succeeded { get; init; }
    public long Failed { get; init; }
    public long Dropped { get; init; }
    public double AchievedRps { get; init; }
    public double SuccessRatePercent { get; init; }
    public long BytesReceived { get; init; }

    public LatencyStats Latency { get; init; } = new();

    /// <summary>Counts by exact status code ("200", "404", ...).</summary>
    public Dictionary<string, long> StatusCodes { get; init; } = [];

    /// <summary>Counts of transport errors ("Timeout", "ConnectionRefused", ...).</summary>
    public Dictionary<string, long> Errors { get; init; } = [];

    public List<ErrorSample> ErrorSamples { get; init; } = [];
}

public sealed class RunListItem
{
    public Guid Id { get; init; }
    public string Name { get; init; } = "";
    public RunStatus Status { get; init; }
    public string Method { get; init; } = "";
    public string Url { get; init; } = "";
    public int RatePerSecond { get; init; }
    public int DurationSeconds { get; init; }
    public DateTimeOffset StartedAt { get; init; }
    public DateTimeOffset? EndedAt { get; init; }
    public double? P95Ms { get; init; }
    public double? SuccessRatePercent { get; init; }
}

public sealed class RunDetails
{
    public Guid Id { get; init; }
    public string Name { get; init; } = "";
    public RunStatus Status { get; init; }
    public string? FailureReason { get; init; }
    public DateTimeOffset StartedAt { get; init; }
    public DateTimeOffset? EndedAt { get; init; }
    public double ElapsedSeconds { get; init; }

    /// <summary>The request that was run, with secrets masked.</summary>
    public RequestSpec Request { get; init; } = new();
    public LoadProfile Load { get; init; } = new();

    /// <summary>Running totals so far (final once the run has ended).</summary>
    public RunSummary Summary { get; init; } = new();
    public MetricsSnapshot? LatestSnapshot { get; init; }
}

public sealed class PreviewResponse
{
    public int? StatusCode { get; init; }
    public string? ReasonPhrase { get; init; }
    public double LatencyMs { get; init; }
    public long BytesReceived { get; init; }
    public Dictionary<string, string> Headers { get; init; } = [];
    public string? Body { get; init; }
    public bool BodyTruncated { get; init; }
    public string? Error { get; init; }
    public string? ErrorMessage { get; init; }

    /// <summary>The final URL that was called (after path and query params).</summary>
    public string Url { get; init; } = "";
}
