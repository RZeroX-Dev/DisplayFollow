using DisplayFollow.Core;
using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using static DisplayFollow.Platform.NativeMethods;

namespace DisplayFollow.Platform;

internal sealed class Win32MonitorProvider : IMonitorProvider
{
    public unsafe IReadOnlyList<MonitorInfo> GetMonitors()
    {
        var list = new List<MonitorInfo>();
        var names = MonitorNames.Query();

        EnumDisplayMonitors(0, 0, (hMon, hdc, ref clip, data) =>
        {
            var info = new MONITORINFOEX { cbSize = Unsafe.SizeOf<MONITORINFOEX>() };
            if (!GetMonitorInfo(hMon, ref info)) return true;

            var deviceName = new string(info.szDevice);
            var scale = 1.0;
            if (GetDpiForMonitor(hMon, MDT_EFFECTIVE_DPI, out var dpiX, out _) == 0 && dpiX > 0)
                scale = dpiX / 96.0;

            list.Add(new MonitorInfo(
                deviceName,
                0,
                ToRect(info.rcMonitor),
                ToRect(info.rcWork),
                (info.dwFlags & MONITORINFOF_PRIMARY) != 0,
                scale,
                names.TryGetValue(deviceName, out var name) ? name : ""));
            return true;
        }, 0);

        return MonitorLocator.Number(list);
    }

    internal static PixelRect ToRect(RECT rect) => new(rect.Left, rect.Top, rect.Right, rect.Bottom);
}

internal sealed class Win32CursorProvider : ICursorProvider
{
    public PixelPoint GetCursorPosition() =>
        GetCursorPos(out var point) ? new PixelPoint(point.X, point.Y) : default;
}

internal sealed class Win32WindowApi(ILogger<Win32WindowApi> log) : IWindowApi
{
    private readonly ILogger<Win32WindowApi> _log = log;

    // Process name/elevation lookups are relatively expensive; cache per PID for the process lifetime.
    private readonly ConcurrentDictionary<int, (string Name, string AppName, bool Elevated, long ExpiresAt)> _processCache = new();

    private const long ProcessCacheLifetimeMs = 5 * 60 * 1000;
    private const int ProcessCacheSizeBeforePruning = 256;
    private const int AppNameTimeoutMs = 250;

    public WindowSnapshot? GetSnapshot(nint hwnd)
    {
        if (hwnd == 0 || !IsWindow(hwnd)) return null;
        if (!GetWindowRect(hwnd, out var rect)) return null;

        if (GetWindowThreadProcessId(hwnd, out var processId) == 0) return null;
        var (name, appName, elevated) = GetProcessInfo(processId);

        var style = (long)GetWindowLongPtr(hwnd, GWL_STYLE);
        var exStyle = (long)GetWindowLongPtr(hwnd, GWL_EXSTYLE);

        var placement = new WINDOWPLACEMENT { length = Unsafe.SizeOf<WINDOWPLACEMENT>() };
        var state = WindowShowState.Normal;
        if (GetWindowPlacement(hwnd, ref placement))
        {
            state = placement.showCmd switch
            {
                SW_SHOWMAXIMIZED => WindowShowState.Maximized,
                SW_SHOWMINIMIZED => WindowShowState.Minimized,
                _ => WindowShowState.Normal,
            };
        }

        var cloaked = DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out var cloakedValue, sizeof(int)) == 0 && cloakedValue != 0;

        // A window with WS_EX_APPWINDOW shows in the taskbar even if owned, so treat it as a main window.
        var hasOwner = GetWindow(hwnd, GW_OWNER) != 0 && (exStyle & WS_EX_APPWINDOW) == 0;
        var isChild = (style & WS_CHILD) != 0 || GetAncestor(hwnd, GA_ROOT) != hwnd;
        var isTool = (exStyle & WS_EX_TOOLWINDOW) != 0 && (exStyle & WS_EX_APPWINDOW) == 0
                     || (exStyle & WS_EX_NOACTIVATE) != 0;

        return new WindowSnapshot(
            hwnd, processId, name, GetText(hwnd), GetClass(hwnd), Win32MonitorProvider.ToRect(rect), state,
            IsVisible: IsWindowVisible(hwnd),
            IsToolWindow: isTool,
            HasOwner: hasOwner,
            IsCloaked: cloaked,
            IsChild: isChild,
            IsElevated: elevated,
            AppName: appName);
    }

    public bool MoveWindow(nint hwnd, PixelRect bounds, WindowShowState state)
    {
        const uint flags = SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOOWNERZORDER | SWP_ASYNCWINDOWPOS;

        if (state == WindowShowState.Maximized)
        {
            // A maximized window can't be repositioned directly: restore it without stealing focus,
            // move it onto the target monitor, then maximize it there.
            ShowWindow(hwnd, SW_SHOWNOACTIVATE);
            var positioned = SetWindowPos(hwnd, 0, bounds.Left, bounds.Top, bounds.Width, bounds.Height, flags & ~SWP_ASYNCWINDOWPOS);
            var positionError = positioned ? 0 : Marshal.GetLastWin32Error(); // read before ShowWindow can change it
            ShowWindow(hwnd, SW_MAXIMIZE);
            if (!positioned && _log.IsEnabled(LogLevel.Debug))
                _log.LogDebug("SetWindowPos failed for maximized 0x{Handle:X}: error {Error}", hwnd, positionError);
            return positioned;
        }

        if (SetWindowPos(hwnd, 0, bounds.Left, bounds.Top, bounds.Width, bounds.Height, flags)) return true;

        var error = Marshal.GetLastWin32Error();
        if (_log.IsEnabled(LogLevel.Debug))
            _log.LogDebug("SetWindowPos failed for 0x{Handle:X}: error {Error}", hwnd, error);
        return false;
    }

    /// <summary>
    /// Process details are cached per process ID, but only for a few minutes, so a reused ID
    /// can't keep showing the previous program's name when the process-start trace isn't running.
    /// </summary>
    private (string Name, string AppName, bool Elevated) GetProcessInfo(int processId)
    {
        var now = Environment.TickCount64;
        if (_processCache.TryGetValue(processId, out var cached) && now < cached.ExpiresAt)
            return (cached.Name, cached.AppName, cached.Elevated);

        var (name, appName, elevated) = LookupProcess(processId);
        _processCache[processId] = (name, appName, elevated, now + ProcessCacheLifetimeMs);

        if (_processCache.Count > ProcessCacheSizeBeforePruning)
            foreach (var (id, entry) in _processCache)
                if (now >= entry.ExpiresAt)
                    _processCache.TryRemove(id, out _);

        return (name, appName, elevated);
    }

    /// <summary>The name Windows shows under the exe's Properties > Details, such as "Notepad++".</summary>
    private static string LookupAppName(string path, string processName)
    {
        // Reading version info touches the exe on disk, which can be slow for a program on a network
        // drive. Wait briefly and otherwise settle for the process name, rather than freezing the app.
        var lookup = Task.Run(() => ReadAppName(path, processName));
        return lookup.Wait(AppNameTimeoutMs) ? lookup.Result : processName;
    }

    private static string ReadAppName(string path, string processName)
    {
        try
        {
            var info = FileVersionInfo.GetVersionInfo(path);
            return AppNames.Choose(info.FileDescription, info.ProductName, processName);
        }
        catch (Exception)
        {
            return processName; // no readable version info; the process name will do
        }
    }

    public void ForgetProcess(int processId) => _processCache.TryRemove(processId, out _);

    private static unsafe string GetText(nint hwnd)
    {
        var length = GetWindowTextLength(hwnd);
        if (length <= 0) return "";

        var buffer = new char[length + 1];
        fixed (char* text = buffer)
        {
            var copied = GetWindowText(hwnd, text, buffer.Length);
            return copied > 0 ? new string(text, 0, copied) : "";
        }
    }

    private static unsafe string GetClass(nint hwnd)
    {
        const int capacity = 256;
        char* buffer = stackalloc char[capacity];
        var copied = GetClassName(hwnd, buffer, capacity);
        return copied > 0 ? new string(buffer, 0, copied) : "";
    }

    private unsafe (string Name, string AppName, bool Elevated) LookupProcess(int processId)
    {
        var processHandle = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, processId);
        if (processHandle == 0) return ($"pid {processId}", "", false);

        try
        {
            var name = $"pid {processId}";
            var appName = "";
            const int capacity = 1024;
            char* buffer = stackalloc char[capacity];
            var size = capacity;
            if (QueryFullProcessImageName(processHandle, 0, buffer, ref size))
            {
                var path = new string(buffer, 0, size);
                name = Path.GetFileNameWithoutExtension(path);
                appName = LookupAppName(path, name);
            }

            var elevated = false;
            if (OpenProcessToken(processHandle, TOKEN_QUERY, out var token))
            {
                try
                {
                    if (GetTokenInformation(token, TokenElevation, out var elevation, sizeof(int), out _))
                        elevated = elevation != 0;
                }
                finally { CloseHandle(token); }
            }

            return (name, appName, elevated);
        }
        finally
        {
            CloseHandle(processHandle);
        }
    }
}
