using LoadTester.Api.Infrastructure;
using LoadTester.Api.Services.Engine;
using Microsoft.Extensions.Options;

namespace LoadTester.Api.Services;

/// <summary>
/// In-memory run history. There's no database: runs are kept until the history
/// limit is hit or the process restarts. Only one run may be active at a time.
/// </summary>
public interface IRunRegistry
{
    /// <summary>Adds the run, or returns false if another run is still active.</summary>
    bool TryAdd(LoadRun run, out LoadRun? activeRun);
    LoadRun? Get(Guid id);
    LoadRun? Active { get; }

    /// <summary>All runs, newest first.</summary>
    IReadOnlyList<LoadRun> List();
}

public sealed class RunRegistry(IOptions<LoadTesterOptions> options) : IRunRegistry
{
    private readonly object _lock = new();
    private readonly List<LoadRun> _runs = [];
    private readonly int _maxRuns = Math.Max(1, options.Value.MaxRunsInHistory);

    public bool TryAdd(LoadRun run, out LoadRun? activeRun)
    {
        lock (_lock)
        {
            activeRun = _runs.FirstOrDefault(r => r.IsActive);
            if (activeRun is not null)
                return false;

            _runs.Insert(0, run);

            // Drop the oldest finished runs beyond the limit.
            for (int i = _runs.Count - 1; i >= 0 && _runs.Count > _maxRuns; i--)
            {
                if (!_runs[i].IsActive)
                    _runs.RemoveAt(i);
            }
            return true;
        }
    }

    public LoadRun? Get(Guid id)
    {
        lock (_lock) return _runs.FirstOrDefault(r => r.Id == id);
    }

    public LoadRun? Active
    {
        get { lock (_lock) return _runs.FirstOrDefault(r => r.IsActive); }
    }

    public IReadOnlyList<LoadRun> List()
    {
        lock (_lock) return _runs.ToList();
    }
}
