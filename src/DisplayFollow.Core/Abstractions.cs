namespace DisplayFollow.Core;

/// <summary>Reads the current display layout.</summary>
public interface IMonitorProvider
{
    IReadOnlyList<MonitorInfo> GetMonitors();
}

/// <summary>Reads the mouse position in physical virtual-screen pixels.</summary>
public interface ICursorProvider
{
    PixelPoint GetCursorPosition();
}

/// <summary>Reads and moves top-level windows.</summary>
public interface IWindowApi
{
    WindowSnapshot? GetSnapshot(nint handle);

    /// <summary>Moves a window, restoring its maximized state on the new monitor if it had one.</summary>
    bool MoveWindow(nint handle, PixelRect bounds, WindowShowState state);
}
