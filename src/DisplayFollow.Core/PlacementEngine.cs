namespace DisplayFollow.Core;

public enum PlacementMode
{
    /// <summary>Keep the window's relative position and size, translated into the target monitor.</summary>
    KeepRelativePosition,

    /// <summary>Centre the window on the target monitor, keeping its size.</summary>
    Center,
}

/// <summary>Works out where a window should land on another monitor. Pure and side-effect free.</summary>
public static class PlacementEngine
{
    /// <summary>
    /// Computes the new bounds for a window moving from <paramref name="source"/> to <paramref name="target"/>.
    /// The result always fits inside the target work area.
    /// </summary>
    public static PixelRect ComputeTarget(PixelRect window, MonitorInfo source, MonitorInfo target, PlacementMode mode)
    {
        var sourceArea = source.WorkArea.IsEmpty ? source.Bounds : source.WorkArea;
        var targetArea = target.WorkArea.IsEmpty ? target.Bounds : target.WorkArea;

        // Keep the window's size exactly as it is, the same as dragging it to another monitor by hand.
        // If the monitors use different display scaling, Windows tells the app (WM_DPICHANGED) and the
        // app rescales itself, just as it would after a manual drag. Scaling here as well would double up.
        // The only exception: a window too big for the target work area is shrunk in proportion to the
        // two monitors (a window that filled 80% of a 1440p screen fills about 80% of a 1080p one). Simply
        // clamping it to the work area would make it fill the whole screen.
        var scale = 1.0;
        if (window.Width > targetArea.Width || window.Height > targetArea.Height)
        {
            scale = Math.Min(
                (double)targetArea.Width / Math.Max(1, sourceArea.Width),
                (double)targetArea.Height / Math.Max(1, sourceArea.Height));
            scale = Math.Min(scale, 1.0);
        }

        var width = Math.Clamp((int)Math.Round(window.Width * scale), 1, Math.Max(1, targetArea.Width));
        var height = Math.Clamp((int)Math.Round(window.Height * scale), 1, Math.Max(1, targetArea.Height));

        int left, top;
        if (mode == PlacementMode.Center)
        {
            left = targetArea.Left + (targetArea.Width - width) / 2;
            top = targetArea.Top + (targetArea.Height - height) / 2;
        }
        else
        {
            // Map the free space proportionally: a window hugging the left edge on the source stays
            // hugging the left edge on the target, a centred window stays centred.
            left = targetArea.Left + Proportional(window.Left - sourceArea.Left, sourceArea.Width - window.Width, targetArea.Width - width);
            top = targetArea.Top + Proportional(window.Top - sourceArea.Top, sourceArea.Height - window.Height, targetArea.Height - height);
        }

        left = Math.Clamp(left, targetArea.Left, targetArea.Right - width);
        top = Math.Clamp(top, targetArea.Top, targetArea.Bottom - height);

        return PixelRect.FromSize(left, top, width, height);
    }

    private static int Proportional(int offset, int sourceFreeSpace, int targetFreeSpace)
    {
        if (targetFreeSpace <= 0) return 0;
        if (sourceFreeSpace <= 0) return targetFreeSpace / 2;

        var ratio = Math.Clamp((double)offset / sourceFreeSpace, 0.0, 1.0);
        return (int)Math.Round(ratio * targetFreeSpace);
    }
}
