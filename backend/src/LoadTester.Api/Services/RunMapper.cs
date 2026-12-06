using LoadTester.Api.Models;
using LoadTester.Api.Services.Engine;

namespace LoadTester.Api.Services;

public static class RunMapper
{
    public static RunDetails ToDetails(this LoadRun run) => new()
    {
        Id = run.Id,
        Name = run.Name,
        Status = run.Status,
        FailureReason = run.FailureReason,
        StartedAt = run.StartedAt,
        EndedAt = run.EndedAt,
        ElapsedSeconds = Math.Round(run.ElapsedSeconds, 3),
        Request = run.MaskedRequest,
        Load = run.Load,
        Summary = run.CurrentSummary(),
        LatestSnapshot = run.LatestSnapshot
    };

    public static RunListItem ToListItem(this LoadRun run)
    {
        var summary = run.FinalSummary;
        return new RunListItem
        {
            Id = run.Id,
            Name = run.Name,
            Status = run.Status,
            Method = run.MaskedRequest.Method.ToUpperInvariant(),
            Url = run.MaskedRequest.Url,
            RatePerSecond = run.Load.RatePerSecond,
            DurationSeconds = run.Load.DurationSeconds,
            StartedAt = run.StartedAt,
            EndedAt = run.EndedAt,
            P95Ms = summary?.Latency.P95Ms,
            SuccessRatePercent = summary?.SuccessRatePercent
        };
    }
}
