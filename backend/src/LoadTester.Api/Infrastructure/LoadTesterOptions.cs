namespace LoadTester.Api.Infrastructure;

public sealed class LoadTesterOptions
{
    public const string SectionName = "LoadTester";

    public int MaxRatePerSecond { get; set; } = 20_000;
    public int MaxDurationSeconds { get; set; } = 3600;
    public int MaxConcurrency { get; set; } = 10_000;
    public int MaxTimeoutSeconds { get; set; } = 120;

    /// <summary>Finished runs kept in memory. Oldest are dropped first.</summary>
    public int MaxRunsInHistory { get; set; } = 50;

    /// <summary>
    /// Hosts that may be targeted without the external-target acknowledgement,
    /// in addition to localhost and private network addresses.
    /// </summary>
    public List<string> AllowedTargetHosts { get; set; } = [];

    public List<string> CorsOrigins { get; set; } = [];
}
