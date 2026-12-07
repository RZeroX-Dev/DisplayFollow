namespace DisplayFollow.Core;

/// <summary>A physical display as reported by the OS.</summary>
/// <param name="DeviceName">Stable OS name such as <c>\\.\DISPLAY1</c>.</param>
/// <param name="Number">1-based number shown to the user (left-to-right, then top-to-bottom).</param>
/// <param name="Bounds">Full monitor rectangle.</param>
/// <param name="WorkArea">Monitor rectangle minus the taskbar and docked bars.</param>
/// <param name="IsPrimary">Whether Windows treats this as the primary display.</param>
/// <param name="Scale">DPI scale factor (1.0 = 96 DPI).</param>
public sealed record MonitorInfo(
    string DeviceName,
    int Number,
    PixelRect Bounds,
    PixelRect WorkArea,
    bool IsPrimary,
    double Scale = 1.0,
    string FriendlyName = "")
{
    public string DisplayLabel => $"Monitor {Number}";

    /// <summary>Number and model name together, for logs: "Monitor 2 (ROG PG279Q)".</summary>
    public string LongLabel => $"Monitor {Number} ({Name})";

    /// <summary>The model name from the monitor's EDID (e.g. "DELL U2723QE"), or a generic fallback.</summary>
    public string Name => string.IsNullOrWhiteSpace(FriendlyName) ? $"Display {Number}" : FriendlyName;
}

public enum WindowShowState
{
    Normal,
    Maximized,
    Minimized,
}

/// <summary>Everything the router needs to know about a top-level window at one moment.</summary>
public sealed record WindowSnapshot(
    nint Handle,
    int ProcessId,
    string ProcessName,
    string Title,
    string ClassName,
    PixelRect Bounds,
    WindowShowState State,
    bool IsVisible = true,
    bool IsToolWindow = false,
    bool HasOwner = false,
    bool IsCloaked = false,
    bool IsChild = false,
    bool IsElevated = false,
    string AppName = "")
{
    /// <summary>The program's friendly name when known (like "Notepad++"), otherwise its process name.</summary>
    public string DisplayName => string.IsNullOrWhiteSpace(AppName) ? ProcessName : AppName;
}

public enum RoutingOutcome
{
    Moved,
    Skipped,
    Failed,
}

public enum SkipReason
{
    None,
    Disabled,
    WindowGone,
    AlreadyHandled,
    NotEligible,
    OwnWindow,
    IgnoredByRule,
    SingleMonitor,
    AlreadyOnTarget,
    Minimized,
    NoTargetMonitor,
}

/// <summary>The result of routing one window, used for logs and the activity feed.</summary>
public sealed record RoutingDecision(
    RoutingOutcome Outcome,
    SkipReason Reason,
    WindowSnapshot? Window,
    MonitorInfo? From,
    MonitorInfo? To,
    PixelRect? NewBounds,
    string Detail,
    DateTimeOffset Timestamp)
{
    public static RoutingDecision Skip(SkipReason reason, WindowSnapshot? window, string detail, DateTimeOffset timestamp,
        MonitorInfo? fromMonitor = null, MonitorInfo? toMonitor = null) =>
        new(RoutingOutcome.Skipped, reason, window, fromMonitor, toMonitor, null, detail, timestamp);
}
