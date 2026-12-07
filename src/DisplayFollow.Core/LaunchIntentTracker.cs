using System.Collections.Concurrent;

namespace DisplayFollow.Core;

/// <summary>
/// Remembers which monitor the user was on at the moment each process started.
/// A window that appears seconds later can then be sent to where the user actually
/// launched it, even if the mouse has moved on since.
/// </summary>
public sealed class LaunchIntentTracker(TimeProvider? time = null)
{
    private sealed record Entry(int ParentProcessId, string MonitorDeviceName, DateTimeOffset At);

    private readonly ConcurrentDictionary<int, Entry> _entries = new();
    private readonly TimeProvider _time = time ?? TimeProvider.System;

    /// <summary>How long a launch is remembered. Slow apps (IDEs, games) can take a while to show a window.</summary>
    public TimeSpan Lifetime { get; set; } = TimeSpan.FromSeconds(45);

    /// <summary>How many parent hops to follow for launcher/stub processes that spawn the real app.</summary>
    public int MaxParentHops { get; set; } = 3;

    public int Count => _entries.Count;

    public void RecordLaunch(int processId, int parentProcessId, string monitorDeviceName)
    {
        _entries[processId] = new Entry(parentProcessId, monitorDeviceName, _time.GetUtcNow());
        PruneIfLarge();
    }

    /// <summary>
    /// Finds the monitor the user launched a process from. Walks up through recently started
    /// parents and returns the oldest one still remembered, so a launcher that spawns the real
    /// app (Steam, JetBrains Toolbox, installers) resolves to where the user clicked the launcher,
    /// not wherever the mouse happened to be when the child started.
    /// Long-running parents such as explorer.exe have no fresh entry, which stops the walk.
    /// </summary>
    public string? Resolve(int processId)
    {
        var now = _time.GetUtcNow();
        var currentProcessId = processId;
        string? result = null;

        for (var hop = 0; hop <= MaxParentHops; hop++)
        {
            if (!_entries.TryGetValue(currentProcessId, out var entry)) break;
            if (now - entry.At > Lifetime) break;

            result = entry.MonitorDeviceName;

            if (entry.ParentProcessId <= 0 || entry.ParentProcessId == currentProcessId) break;
            currentProcessId = entry.ParentProcessId;
        }

        return result;
    }

    public void Forget(int processId) => _entries.TryRemove(processId, out _);

    public void Prune()
    {
        var cutoff = _time.GetUtcNow() - Lifetime;
        foreach (var (processId, entry) in _entries)
            if (entry.At < cutoff)
                _entries.TryRemove(processId, out _);
    }

    private void PruneIfLarge()
    {
        if (_entries.Count > 512) Prune();
    }
}
