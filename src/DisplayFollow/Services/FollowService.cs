using Avalonia.Threading;
using DisplayFollow.Core;
using DisplayFollow.Logging;
using DisplayFollow.Platform;
using Microsoft.Extensions.Logging;

namespace DisplayFollow.Services;

/// <summary>
/// Wires the Windows event sources into the platform-free <see cref="WindowRouter"/>
/// and exposes state for the UI. All public members are used from the UI thread.
/// </summary>
public sealed class FollowService : IDisposable
{
    private readonly ILoggerFactory _loggers;
    private readonly ILogger<FollowService> _log;
    private readonly SettingsStore _store;
    private readonly WinEventWatcher _events;
    private readonly ProcessStartWatcher _processes;
    private readonly Win32WindowApi _windows;
    private readonly StartupManager _startup;

    public IMonitorProvider Monitors { get; }
    public WindowRouter Router { get; }
    public FollowSettings Settings { get; private set; }
    public bool IsElevated { get; }
    public bool LaunchTrackingAvailable => _processes.IsRunning;

    /// <summary>Raised on the UI thread for every routing decision.</summary>
    public event Action<RoutingDecision>? Routed;

    /// <summary>Raised on the UI thread when settings change (including pause/resume).</summary>
    public event Action? SettingsChanged;

    /// <summary>Raised on the UI thread when a display is connected, removed, rearranged or rescaled.</summary>
    public event Action<IReadOnlyList<MonitorInfo>>? MonitorsChanged;

    /// <summary>The display layout as of the last check (refreshed every few seconds).</summary>
    public IReadOnlyList<MonitorInfo> CurrentMonitors { get; private set; } = [];

    private readonly CachingMonitorProvider _monitorCache;
    private readonly DispatcherTimer _locationTimer;
    private DispatcherTimer? _monitorPoll;
    private string _monitorSignature = "";

    public FollowService(ILoggerFactory loggers)
    {
        _loggers = loggers;
        _log = loggers.CreateLogger<FollowService>();
        _store = new SettingsStore(Path.Combine(SettingsStore.DefaultDirectory, "settings.json"), loggers.CreateLogger<SettingsStore>());
        Settings = _store.Load();
        LogSetup.Apply(Settings.LogLevel);

        IsElevated = Elevation.IsElevated();
        _monitorCache = new CachingMonitorProvider(new Win32MonitorProvider());
        Monitors = _monitorCache;
        _windows = new Win32WindowApi(loggers.CreateLogger<Win32WindowApi>());
        _events = new WinEventWatcher(loggers.CreateLogger<WinEventWatcher>());
        _processes = new ProcessStartWatcher(loggers.CreateLogger<ProcessStartWatcher>());
        _startup = new StartupManager(loggers.CreateLogger<StartupManager>());

        Router = new WindowRouter(
            Settings, Monitors, new Win32CursorProvider(), _windows, new LaunchIntentTracker(),
            log: loggers.CreateLogger<WindowRouter>());

        // Window position changes are only watched while a move of ours is settling.
        _locationTimer = new DispatcherTimer();
        _locationTimer.Tick += (_, _) =>
        {
            _locationTimer.Stop();
            _events.StopLocationTracking();
        };

        Router.Routed += decision =>
        {
            WatchForRestoredPosition(decision);
            Dispatcher.UIThread.Post(() => Routed?.Invoke(decision));
        };
    }

    /// <summary>
    /// After we move a window, some apps jump it back to where they remember it. Listen for position
    /// changes just long enough to catch that, then stop, since the hook sees every window move on the system.
    /// This runs the moment the decision is made, so the hook is in place before the app can react.
    /// </summary>
    private void WatchForRestoredPosition(RoutingDecision decision)
    {
        if (decision.Outcome != RoutingOutcome.Moved || !Dispatcher.UIThread.CheckAccess()) return;

        _events.StartLocationTracking();
        _locationTimer.Stop();
        _locationTimer.Interval = TimeSpan.FromMilliseconds(Math.Max(0, Settings.SettleWindowMs) + 500);
        _locationTimer.Start();
    }

    public void Start()
    {
        Dispatcher.UIThread.VerifyAccess();

        if (!IsElevated)
            _log.LogWarning("Not running as administrator: windows from elevated apps can't be moved");

        var monitors = _monitorCache.Refresh();
        CurrentMonitors = monitors;
        _monitorSignature = Signature(monitors);
        if (_log.IsEnabled(LogLevel.Information))
            _log.LogInformation("DisplayFollow started. {Count} monitor(s): {List}", monitors.Count,
                string.Join(", ", monitors.Select(monitor => $"{monitor.DisplayLabel} {monitor.Bounds.Width}x{monitor.Bounds.Height} @{monitor.Scale:P0}{(monitor.IsPrimary ? " primary" : "")} ({monitor.Name})")));

        // Cheap enough to poll (two Win32 calls); catches docking, hot-plugging and scale changes.
        _monitorPoll = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _monitorPoll.Tick += (_, _) => CheckMonitors();
        _monitorPoll.Start();

        _events.WindowShown += OnWindowShown;
        _events.WindowDestroyed += handle => Router.OnWindowDestroyed(handle);
        _events.ForegroundChanged += handle => Router.OnForegroundChanged(handle);
        _events.WindowMoved += handle => Router.OnWindowMoved(handle);
        _events.Start();

        _processes.ProcessStarted += (processId, parent, name) =>
        {
            _windows.ForgetProcess(processId); // PIDs get reused; drop any stale name/elevation cache
            Router.OnProcessStarted(processId, parent, name);
        };
        _processes.Start();

        // Reconcile the start-with-Windows task with the saved preference. Turning it on also refreshes
        // the exe path stored in the task, in case the app was moved.
        _startup.SetEnabled(Settings.StartWithWindows);
    }

    private void CheckMonitors()
    {
        var monitors = _monitorCache.Refresh();
        var signature = Signature(monitors);
        if (signature == _monitorSignature) return;

        _monitorSignature = signature;
        CurrentMonitors = monitors;
        if (_log.IsEnabled(LogLevel.Information))
            _log.LogInformation("Display layout changed: {List}",
                string.Join(", ", monitors.Select(monitor => $"{monitor.DisplayLabel} {monitor.Name} {monitor.Bounds.Width}x{monitor.Bounds.Height} @{monitor.Scale:P0}")));
        MonitorsChanged?.Invoke(monitors);
    }

    private static string Signature(IReadOnlyList<MonitorInfo> monitors) =>
        string.Join("|", monitors.Select(monitor => $"{monitor.DeviceName}:{monitor.Bounds}:{monitor.WorkArea}:{monitor.Scale}:{monitor.FriendlyName}"));

    /// <summary>Applies a single change from outside the settings page (e.g. the tray menu).</summary>
    public void Update(Action<FollowSettings> change)
    {
        var copy = Settings.Clone();
        change(copy);
        Apply(copy);
    }

    private void OnWindowShown(nint hwnd)
    {
        // Give the app a moment to finish positioning itself before we decide.
        var delay = TimeSpan.FromMilliseconds(Math.Max(0, Settings.MoveDelayMs));
        if (delay == TimeSpan.Zero)
            Router.OnWindowShown(hwnd);
        else
            DispatcherTimer.RunOnce(() => Router.OnWindowShown(hwnd), delay, DispatcherPriority.Normal);
    }

    public void SetEnabled(bool enabled)
    {
        if (Settings.Enabled == enabled) return;
        Settings.Enabled = enabled;
        if (enabled) _log.LogInformation("Window Monitoring enabled");
        else _log.LogInformation("Window Monitoring disabled");
        Save();
    }

    /// <summary>Replaces settings with an edited copy, persists them and applies side effects.</summary>
    public void Apply(FollowSettings updated)
    {
        var startupChanged = updated.StartWithWindows != Settings.StartWithWindows;

        Settings = updated;
        Router.Settings = updated;
        LogSetup.Apply(updated.LogLevel);

        if (startupChanged && !_startup.SetEnabled(updated.StartWithWindows))
            updated.StartWithWindows = !updated.StartWithWindows; // reflect reality if the task couldn't be changed

        Save();
    }

    private void Save()
    {
        try
        {
            _store.Save(Settings);
        }
        catch (Exception exception)
        {
            _log.LogError(exception, "Couldn't save settings to {Path}", _store.FilePath);
        }
        SettingsChanged?.Invoke();
    }

    public void Dispose()
    {
        _monitorPoll?.Stop();
        _locationTimer.Stop();
        _events.Dispose();
        _processes.Dispose();
        _log.LogInformation("DisplayFollow stopped");
    }
}
