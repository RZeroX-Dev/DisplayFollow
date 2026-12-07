namespace DisplayFollow.Core;

/// <summary>
/// Remembers the display layout for a moment, so a burst of events (a build starting hundreds of
/// processes, say) doesn't ask Windows for the full layout each time. <see cref="Refresh"/> always asks
/// Windows, and is what the periodic display check uses to notice changes.
/// </summary>
public sealed class CachingMonitorProvider(IMonitorProvider inner, TimeSpan? lifetime = null, TimeProvider? time = null) : IMonitorProvider
{
    private readonly Lock _gate = new();
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private IReadOnlyList<MonitorInfo> _cached = [];
    private DateTimeOffset _readAt = DateTimeOffset.MinValue;

    /// <summary>How long a reading is reused. Short, so a changed layout is picked up almost immediately.</summary>
    public TimeSpan Lifetime { get; } = lifetime ?? TimeSpan.FromSeconds(1);

    public IReadOnlyList<MonitorInfo> GetMonitors()
    {
        lock (_gate)
        {
            if (_time.GetUtcNow() - _readAt < Lifetime) return _cached;
        }

        return Refresh();
    }

    /// <summary>Reads the layout from Windows now and keeps it for later calls.</summary>
    public IReadOnlyList<MonitorInfo> Refresh()
    {
        var fresh = inner.GetMonitors(); // not under the lock: this call can take a moment
        lock (_gate)
        {
            _cached = fresh;
            _readAt = _time.GetUtcNow();
        }
        return fresh;
    }
}
