using Avalonia;
using Avalonia.Controls;
using DisplayFollow.Platform;

namespace DisplayFollow.Shell;

internal static class WindowPlacement
{
    /// <summary>
    /// Sizes the window to fit the work area of the screen under the mouse and centres it there.
    /// Without this, a 1280x740 window on a 1080p screen at 150% scaling is taller than the
    /// usable area, and Windows shows it filling the screen as if it were maximized.
    /// </summary>
    public static void FitOnCursorScreen(Window window)
    {
        var cursor = new Win32CursorProvider().GetCursorPosition();
        var screen = window.Screens.ScreenFromPoint(new PixelPoint(cursor.X, cursor.Y))
                     ?? window.Screens.All.FirstOrDefault(candidate => candidate.IsPrimary)
                     ?? (window.Screens.All.Count > 0 ? window.Screens.All[0] : null);
        if (screen is null) return;

        var area = screen.WorkingArea;
        var scale = screen.Scaling > 0 ? screen.Scaling : 1.0;

        // Leave a margin around the window so it never touches the taskbar or screen edges.
        var maxWidth = area.Width / scale * 0.92;
        var maxHeight = area.Height / scale * 0.92;
        window.MinWidth = Math.Min(window.MinWidth, maxWidth);
        window.MinHeight = Math.Min(window.MinHeight, maxHeight);
        window.Width = Math.Min(double.IsNaN(window.Width) ? 1280 : window.Width, maxWidth);
        window.Height = Math.Min(double.IsNaN(window.Height) ? 740 : window.Height, maxHeight);

        window.Position = new PixelPoint(
            area.X + (int)((area.Width - window.Width * scale) / 2),
            area.Y + (int)((area.Height - window.Height * scale) / 2));
    }
}
