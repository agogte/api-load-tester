using LoadTester.Api.Infrastructure;
using LoadTester.Api.Models;
using LoadTester.Api.Services;

namespace LoadTester.Api.Orchestrators;

public interface ILoadTestOrchestrator
{
    Task<RunDetails> StartAsync(StartRunRequest request, CancellationToken ct);
    RunDetails Stop(Guid id);
    RunDetails Get(Guid id);
    RunDetails? GetActive();
    IReadOnlyList<RunListItem> List();
    IReadOnlyList<MetricsSnapshot> GetTimeseries(Guid id, int fromSecond);
}

/// <summary>Validates input, builds the request, and coordinates the services that run it.</summary>
public sealed class LoadTestOrchestrator(
    IRequestBuilderService requestBuilder,
    IGuardrailService guardrails,
    ILoadTestService loadTests,
    IRunRegistry registry) : ILoadTestOrchestrator
{
    public async Task<RunDetails> StartAsync(StartRunRequest request, CancellationToken ct)
    {
        guardrails.ValidateLoadProfile(request.Load);
        var template = requestBuilder.Build(request.Request);
        await guardrails.ValidateTargetAsync(template.Uri, request.AcknowledgeExternalTarget, ct);

        var name = string.IsNullOrWhiteSpace(request.Name)
            ? $"{template.Method} {template.Uri.Host}{template.Uri.AbsolutePath}"
            : request.Name.Trim();

        var run = await loadTests.StartAsync(name, request.Request, request.Load, template, ct);
        return run.ToDetails();
    }

    public RunDetails Stop(Guid id)
    {
        var run = registry.Get(id) ?? throw new NotFoundException($"Run {id} not found.");
        loadTests.Stop(run);
        return run.ToDetails();
    }

    public RunDetails Get(Guid id) =>
        (registry.Get(id) ?? throw new NotFoundException($"Run {id} not found.")).ToDetails();

    public RunDetails? GetActive() => registry.Active?.ToDetails();

    public IReadOnlyList<RunListItem> List() => registry.List().Select(r => r.ToListItem()).ToList();

    public IReadOnlyList<MetricsSnapshot> GetTimeseries(Guid id, int fromSecond)
    {
        var run = registry.Get(id) ?? throw new NotFoundException($"Run {id} not found.");
        return run.Snapshots.Where(s => s.Second >= fromSecond).ToList();
    }
}
