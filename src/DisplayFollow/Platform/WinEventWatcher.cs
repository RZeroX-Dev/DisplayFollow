using Microsoft.Extensions.Logging;
using static DisplayFollow.Platform.NativeMethods;

namespace DisplayFollow.Platform;

/// <summary>
/// Listens system-wide for windows being shown, focused, moved and destroyed.
/// Must be started on a thread with a message loop (the Avalonia UI thread), because
/// out-of-context WinEvent callbacks are delivered through that thread's message queue.
/// </summary>
internal sealed class WinEventWatcher : IDisposable
{
    private const uint EVENT_OBJECT_UNCLOAKED = 0x8018;

    private readonly ILogger<WinEventWatcher> _log;
    private readonly List<nint> _hooks = [];
    private nint _locationHook;

    // Keep the delegate alive for as long as the hooks exist, or the GC will collect it and crash the process.
    private readonly WinEventProc _proc;

    public event Action<nint>? WindowShown;
    public event Action<nint>? WindowDestroyed;
    public event Action<nint>? ForegroundChanged;
    public event Action<nint>? WindowMoved;

    public WinEventWatcher(ILogger<WinEventWatcher> log)
    {
        _log = log;
        _proc = OnEvent;
    }

    public void Start()
    {
        if (_hooks.Count > 0) return;

        Hook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND);
        Hook(EVENT_OBJECT_DESTROY, EVENT_OBJECT_SHOW); // 0x8001..0x8002: destroy + show
        Hook(EVENT_OBJECT_UNCLOAKED, EVENT_OBJECT_UNCLOAKED); // UWP / Store apps become visible by uncloaking

        if (_log.IsEnabled(LogLevel.Information))
            _log.LogInformation("Window event hooks installed ({Count})", _hooks.Count);
    }

    /// <summary>
    /// Starts listening for windows changing position. Every window move on the system produces an event,
    /// so this is only switched on while a move we made is still settling (see <see cref="StopLocationTracking"/>).
    /// </summary>
    public void StartLocationTracking()
    {
        if (_locationHook != 0) return;
        _locationHook = InstallHook(EVENT_OBJECT_LOCATIONCHANGE, EVENT_OBJECT_LOCATIONCHANGE);
    }

    public void StopLocationTracking()
    {
        if (_locationHook == 0) return;
        UnhookWinEvent(_locationHook);
        _locationHook = 0;
    }

    private void Hook(uint firstEvent, uint lastEvent)
    {
        var hook = InstallHook(firstEvent, lastEvent);
        if (hook != 0) _hooks.Add(hook);
    }

    private nint InstallHook(uint firstEvent, uint lastEvent)
    {
        var hook = SetWinEventHook(firstEvent, lastEvent, 0, _proc, 0, 0, WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
        if (hook == 0)
            _log.LogError("SetWinEventHook failed for events 0x{Min:X}-0x{Max:X}", firstEvent, lastEvent);
        return hook;
    }

    private void OnEvent(nint hook, uint eventType, nint hwnd, int idObject, int idChild, uint thread, uint time)
    {
        // Only whole-window events; this drops the flood of cursor, caret and control events.
        if (hwnd == 0 || idObject != OBJID_WINDOW || idChild != CHILDID_SELF) return;

        try
        {
            switch (eventType)
            {
                case EVENT_OBJECT_SHOW:
                case EVENT_OBJECT_UNCLOAKED:
                    WindowShown?.Invoke(hwnd);
                    break;
                case EVENT_OBJECT_DESTROY:
                    WindowDestroyed?.Invoke(hwnd);
                    break;
                case EVENT_SYSTEM_FOREGROUND:
                    ForegroundChanged?.Invoke(hwnd);
                    break;
                case EVENT_OBJECT_LOCATIONCHANGE:
                    WindowMoved?.Invoke(hwnd);
                    break;
            }
        }
        catch (Exception exception)
        {
            // Never let an exception unwind into user32.
            _log.LogError(exception, "Error handling window event 0x{Event:X} for 0x{Handle:X}", eventType, hwnd);
        }
    }

    public void Dispose()
    {
        StopLocationTracking();
        foreach (var hook in _hooks) UnhookWinEvent(hook);
        _hooks.Clear();
        _log.LogInformation("Window event hooks removed");
    }
}
