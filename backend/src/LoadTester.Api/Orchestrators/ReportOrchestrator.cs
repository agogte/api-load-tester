using LoadTester.Api.Infrastructure;
using LoadTester.Api.Models;
using LoadTester.Api.Services;
using LoadTester.Api.Services.Reports;

namespace LoadTester.Api.Orchestrators;

public interface IReportOrchestrator
{
    ReportFile GetReport(Guid runId, ReportFormat format);
}

public sealed class ReportOrchestrator(IRunRegistry registry, IReportService reports) : IReportOrchestrator
{
    public ReportFile GetReport(Guid runId, ReportFormat format)
    {
        var run = registry.Get(runId) ?? throw new NotFoundException($"Run {runId} not found.");
        if (run.IsActive)
            throw new ConflictException("The run is still in progress. Download the report once it has finished.");
        return reports.Generate(run, format);
    }
}
