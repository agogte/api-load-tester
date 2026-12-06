using LoadTester.Api.Models;
using LoadTester.Api.Services.Engine;

namespace LoadTester.Api.Services;

/// <summary>Pushes live run updates to connected clients (SignalR in production).</summary>
public interface IRunNotifier
{
    Task StatusChangedAsync(LoadRun run);
    Task SnapshotAsync(Guid runId, MetricsSnapshot snapshot);
    Task CompletedAsync(LoadRun run);
}
