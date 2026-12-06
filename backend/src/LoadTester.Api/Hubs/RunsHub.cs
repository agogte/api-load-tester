using LoadTester.Api.Models;
using LoadTester.Api.Services;
using LoadTester.Api.Services.Engine;
using Microsoft.AspNetCore.SignalR;

namespace LoadTester.Api.Hubs;

/// <summary>
/// Live run updates. Clients call <c>JoinRun(runId)</c> to receive
/// <c>Snapshot</c> messages for a run; <c>StatusChanged</c> and <c>RunCompleted</c>
/// go to everyone.
/// </summary>
public sealed class RunsHub : Hub
{
    public Task JoinRun(Guid runId) => Groups.AddToGroupAsync(Context.ConnectionId, GroupName(runId));
    public Task LeaveRun(Guid runId) => Groups.RemoveFromGroupAsync(Context.ConnectionId, GroupName(runId));

    internal static string GroupName(Guid runId) => $"run-{runId}";
}

public sealed class SignalRRunNotifier(IHubContext<RunsHub> hub, ILogger<SignalRRunNotifier> logger) : IRunNotifier
{
    public Task StatusChangedAsync(LoadRun run) =>
        Safe(() => hub.Clients.All.SendAsync("StatusChanged", run.ToListItem()));

    public Task SnapshotAsync(Guid runId, MetricsSnapshot snapshot) =>
        Safe(() => hub.Clients.Group(RunsHub.GroupName(runId)).SendAsync("Snapshot", runId, snapshot));

    public Task CompletedAsync(LoadRun run) =>
        Safe(() => hub.Clients.All.SendAsync("RunCompleted", run.ToDetails()));

    // A broken client connection must never fail a run.
    private async Task Safe(Func<Task> send)
    {
        try { await send(); }
        catch (Exception ex) { logger.LogWarning(ex, "Failed to push run update"); }
    }
}
