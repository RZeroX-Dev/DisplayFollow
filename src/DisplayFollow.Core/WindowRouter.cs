
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System.Collections.Concurrent;

namespace DisplayFollow.Core;

/// <summary>
/// The brain of the app: given "a new window appeared", decides whether and where to move it.
/// Platform-free so it can be unit tested with fakes; the Windows layer feeds it events.
/// </summary>
public sealed class WindowRouter(
    FollowSettings settings,
    IMonitorProvider monitors,
    ICursorProvider cursor,
    IWindowApi windows,
    LaunchIntentTracker launches,
    TimeProvider? time = null,
    ILogger<WindowRouter>? log = null,
    int? ownProcessId = null)
{
    private sealed record Placement(string TargetDevice, PixelRect Bounds, WindowShowState State, DateTimeOffset At)
    {
        public bool Reapplied { get; set; }
    }

    private readonly IMonitorProvider _monitors = monitors;
    private readonly ICursorProvider _cursor = cursor;
    private readonly IWindowApi _windows = windows;
    private readonly LaunchIntentTracker _launches = launches;
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly ILogger _log = (ILogger?)log ?? NullLogger.Instance;
    private readonly int _ownProcessId = ownProcessId ?? Environment.ProcessId;

    private readonly ConcurrentDictionary<nint, byte> _handled = new();
    private readonly ConcurrentDictionary<nint, Placement> _recent = new();
    private string? _lastActiveMonitor;

    public FollowSettings Settings { get; set; } = settings;

    /// <summary>Raised for every decision, moved or skipped.</summary>
    public event Action<RoutingDecision>? Routed;

    /// <summary>A new process started. Snapshot where the user is right now.</summary>
    public void OnProcessStarted(int processId, int parentProcessId, string processName)
    {
        var monitor = MonitorLocator.FromPoint(_monitors.GetMonitors(), _cursor.GetCursorPosition());
        if (monitor is null) return;

        _launches.RecordLaunch(processId, parentProcessId, monitor.DeviceName);
        if (_log.IsEnabled(LogLevel.Debug))
            _log.LogDebug("Process {Name} ({Pid}, parent {Parent}) started while the mouse cursor was on {Monitor}",
                processName, processId, parentProcessId, monitor.LongLabel);
    }

    /// <summary>Focus moved to another window. Remember its monitor for <see cref="TargetSource.LastActiveWindow"/>.</summary>
    public void OnForegroundChanged(nint handle)
    {
        if (_recent.ContainsKey(handle)) return; // don't let our own moves count as "where the user was"

        var window = _windows.GetSnapshot(handle);
        if (window is null || !WindowFilter.IsCandidate(window, out _)) return;

        var monitor = MonitorLocator.FromRect(_monitors.GetMonitors(), window.Bounds);
        if (monitor is not null) _lastActiveMonitor = monitor.DeviceName;
    }

    public void OnWindowDestroyed(nint handle)
    {
        _handled.TryRemove(handle, out _);
        _recent.TryRemove(handle, out _);
    }

    /// <summary>A top-level window was shown for the first time. Decide and act.</summary>
    public RoutingDecision OnWindowShown(nint handle)
    {
        var decision = Decide(handle);
        Log(decision);
        Routed?.Invoke(decision);
        return decision;
    }

    /// <summary>
    /// A window we recently moved changed position. If the app dragged it back to another
    /// monitor during the settle window, put it back once.
    /// </summary>
    public RoutingDecision? OnWindowMoved(nint handle)
    {
        if (!_recent.TryGetValue(handle, out var placement)) return null;

        var now = _time.GetUtcNow();
        if (now - placement.At > TimeSpan.FromMilliseconds(Settings.SettleWindowMs))
        {
            _recent.TryRemove(handle, out _);
            return null;
        }

        if (placement.Reapplied) return null;

        var window = _windows.GetSnapshot(handle);
        if (window is null) return null;

        var monitors = _monitors.GetMonitors();
        var current = MonitorLocator.FromRect(monitors, window.Bounds);
        if (current is null || string.Equals(current.DeviceName, placement.TargetDevice, StringComparison.OrdinalIgnoreCase))
            return null;

        placement.Reapplied = true;
        var target = MonitorLocator.ByDeviceName(monitors, placement.TargetDevice);
        var moved = _windows.MoveWindow(handle, placement.Bounds, placement.State);

        var decision = new RoutingDecision(
            moved ? RoutingOutcome.Moved : RoutingOutcome.Failed, SkipReason.None, window, current, target, placement.Bounds,
            "the application restored its previous window position after opening", now);
        Log(decision);
        Routed?.Invoke(decision);
        return decision;
    }

    private RoutingDecision Decide(nint handle)
    {
        var now = _time.GetUtcNow();

        if (!Settings.Enabled)
            return RoutingDecision.Skip(SkipReason.Disabled, null, "Window Monitoring is disabled", now);

        if (_handled.ContainsKey(handle))
            return RoutingDecision.Skip(SkipReason.AlreadyHandled, null, "The window has already been handled", now);

        var window = _windows.GetSnapshot(handle);
        if (window is null)
            return RoutingDecision.Skip(SkipReason.WindowGone, null, "The window closed before it could be moved", now);

        if (window.ProcessId == _ownProcessId)
        {
            _handled.TryAdd(handle, 0);
            return RoutingDecision.Skip(SkipReason.OwnWindow, window, "DisplayFollow's own window", now);
        }

        // Not marked handled: a window can become eligible later (e.g. a splash that turns into the main window).
        if (!WindowFilter.IsCandidate(window, out var ineligibleReason))
            return RoutingDecision.Skip(SkipReason.NotEligible, window, ineligibleReason, now);

        _handled.TryAdd(handle, 0);

        var monitors = _monitors.GetMonitors();
        if (monitors.Count < 2)
            return RoutingDecision.Skip(SkipReason.SingleMonitor, window, "Only one display is connected", now);

        if (window.State == WindowShowState.Minimized)
            return RoutingDecision.Skip(SkipReason.Minimized, window, "The window was opened minimised", now);

        var rule = RuleEngine.Match(Settings.Rules, window);
        if (rule?.Action == RuleAction.Ignore)
            return RoutingDecision.Skip(SkipReason.IgnoredByRule, window, $"Ignored by rule '{rule.ProcessPattern}'", now);

        var (target, source) = ResolveTarget(window, monitors, rule);
        var current = MonitorLocator.FromRect(monitors, window.Bounds);

        if (target is null || current is null)
            return RoutingDecision.Skip(SkipReason.NoTargetMonitor, window, "Unable to determine the target monitor", now, current);

        if (string.Equals(target.DeviceName, current.DeviceName, StringComparison.OrdinalIgnoreCase))
            return RoutingDecision.Skip(SkipReason.AlreadyOnTarget, window, $"Already on {target.LongLabel}; {source}", now, current, target);

        var bounds = PlacementEngine.ComputeTarget(window.Bounds, current, target, Settings.PlacementMode);
        var moved = _windows.MoveWindow(handle, bounds, window.State);

        if (!moved)
            return new RoutingDecision(RoutingOutcome.Failed, SkipReason.None, window, current, target, bounds,
                "Windows prevented the window from being moved" + (window.IsElevated ? ". The window's application is running as administrator, so DisplayFollow needs to run as administrator too" : ""), now);

        _recent[handle] = new Placement(target.DeviceName, bounds, window.State, now);
        PruneRecent(now);

        return new RoutingDecision(RoutingOutcome.Moved, SkipReason.None, window, current, target, bounds, source, now);
    }

    private const string MouseReason = "your mouse cursor was on that monitor when the application opened";

    /// <summary>Picks the target monitor. The reason reads as the end of "Moved to X because ...".</summary>
    private (MonitorInfo? Target, string Source) ResolveTarget(WindowSnapshot window, IReadOnlyList<MonitorInfo> monitors, AppRule? rule)
    {
        if (rule?.Action == RuleAction.AlwaysOnMonitor)
        {
            var pinned = MonitorLocator.ByNumber(monitors, rule.MonitorNumber);
            if (pinned is not null) return (pinned, $"an app rule assigns it to that monitor");
            _log.LogWarning("Rule for {Pattern} is set to monitor {Number}, which isn't connected. Using the default monitor settings instead",
                rule.ProcessPattern, rule.MonitorNumber);
        }

        var cursorMonitor = MonitorLocator.FromPoint(monitors, _cursor.GetCursorPosition());

        switch (Settings.TargetSource)
        {
            case TargetSource.LaunchPoint:
                var launched = MonitorLocator.ByDeviceName(monitors, _launches.Resolve(window.ProcessId));
                return launched is not null ? (launched, "the application was launched from that monitor") : (cursorMonitor, MouseReason);

            case TargetSource.LastActiveWindow:
                var active = MonitorLocator.ByDeviceName(monitors, _lastActiveMonitor);
                return active is not null ? (active, "the application's last active window was on that monitor") : (cursorMonitor, MouseReason);

            default:
                return (cursorMonitor, MouseReason);
        }
    }

    private void PruneRecent(DateTimeOffset now)
    {
        if (_recent.Count < 64) return;
        var settle = TimeSpan.FromMilliseconds(Settings.SettleWindowMs);
        foreach (var (handle, placement) in _recent)
            if (now - placement.At > settle)
                _recent.TryRemove(handle, out _);
    }

    private void Log(RoutingDecision decision)
    {
        // Built only when a message is actually written, because most windows are skipped quietly.
        // Window titles can hold private details (document names, web pages), so they only go in the log when debugging.
        string AppLabel() =>
            decision.Window is null ? "?"
            : _log.IsEnabled(LogLevel.Debug) ? $"{decision.Window.DisplayName} \"{Truncate(decision.Window.Title)}\""
            : decision.Window.DisplayName;

        switch (decision.Outcome)
        {
            case RoutingOutcome.Moved:
                if (_log.IsEnabled(LogLevel.Information))
                    _log.LogInformation("Moved {App} from {From} to {To} at {Bounds} because {Detail}",
                        AppLabel(), decision.From?.LongLabel, decision.To?.LongLabel, decision.NewBounds, decision.Detail);
                break;
            case RoutingOutcome.Failed:
                if (_log.IsEnabled(LogLevel.Warning))
                    _log.LogWarning("Couldn't move {App} from {From} to {To}: {Detail}",
                        AppLabel(), decision.From?.LongLabel, decision.To?.LongLabel, decision.Detail);
                break;
            default:
                if (decision.Reason is SkipReason.NotEligible or SkipReason.AlreadyHandled or SkipReason.WindowGone or SkipReason.OwnWindow)
                {
                    if (_log.IsEnabled(LogLevel.Trace))
                        _log.LogTrace("Skipped {App}: {Detail}", AppLabel(), decision.Detail);
                }
                else if (_log.IsEnabled(LogLevel.Debug))
                {
                    _log.LogDebug("Left {App} alone: {Detail}", AppLabel(), decision.Detail);
                }
                break;
        }
    }

    private static string Truncate(string text) => text.Length <= 60 ? text : text[..57] + "...";
}
