namespace DisplayFollow.Core;

/// <summary>Pure lookups that answer "which monitor is this on?".</summary>
public static class MonitorLocator
{
    /// <summary>
    /// Returns the monitor containing <paramref name="point"/>, or the nearest one when the point
    /// falls in a gap between displays (mirrors MONITOR_DEFAULTTONEAREST).
    /// </summary>
    public static MonitorInfo? FromPoint(IReadOnlyList<MonitorInfo> monitors, PixelPoint point)
    {
        if (monitors.Count == 0) return null;

        foreach (var monitor in monitors)
            if (monitor.Bounds.Contains(point))
                return monitor;

        return monitors.MinBy(monitor => monitor.Bounds.DistanceSquaredTo(point));
    }

    /// <summary>
    /// Returns the monitor with the largest overlap with <paramref name="rect"/>,
    /// falling back to the monitor nearest its centre when it overlaps none.
    /// </summary>
    public static MonitorInfo? FromRect(IReadOnlyList<MonitorInfo> monitors, PixelRect rect)
    {
        if (monitors.Count == 0) return null;

        MonitorInfo? best = null;
        long bestArea = 0;
        foreach (var monitor in monitors)
        {
            var area = monitor.Bounds.Intersect(rect).Area;
            if (area > bestArea)
            {
                bestArea = area;
                best = monitor;
            }
        }

        return best ?? FromPoint(monitors, rect.Center);
    }

    public static MonitorInfo? ByNumber(IReadOnlyList<MonitorInfo> monitors, int number) =>
        monitors.FirstOrDefault(monitor => monitor.Number == number);

    public static MonitorInfo? ByDeviceName(IReadOnlyList<MonitorInfo> monitors, string? deviceName) =>
        deviceName is null
            ? null
            : monitors.FirstOrDefault(monitor => string.Equals(monitor.DeviceName, deviceName, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Assigns user-facing numbers left-to-right then top-to-bottom, so "Monitor 1" is the
    /// physically leftmost display regardless of the order the OS enumerates them.
    /// </summary>
    public static IReadOnlyList<MonitorInfo> Number(IEnumerable<MonitorInfo> monitors) =>
        [.. monitors
            .OrderBy(monitor => monitor.Bounds.Left)
            .ThenBy(monitor => monitor.Bounds.Top)
            .Select((monitor, index) => monitor with { Number = index + 1 })];
}
