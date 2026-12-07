namespace DisplayFollow.Core.Tests;

public class PlacementEngineTests
{
    private static void AssertInside(PixelRect outer, PixelRect inner)
    {
        Assert.True(inner.Left >= outer.Left, $"{inner} left of {outer}");
        Assert.True(inner.Top >= outer.Top, $"{inner} above {outer}");
        Assert.True(inner.Right <= outer.Right, $"{inner} right of {outer}");
        Assert.True(inner.Bottom <= outer.Bottom, $"{inner} below {outer}");
    }

    [Fact]
    public void Keeps_relative_position_between_identical_monitors()
    {
        var window = PixelRect.FromSize(1920 + 200, 100, 800, 600);

        var result = PlacementEngine.ComputeTarget(window, Layouts.Right, Layouts.Left, PlacementMode.KeepRelativePosition);

        Assert.Equal(PixelRect.FromSize(200, 100, 800, 600), result);
    }

    [Fact]
    public void Centred_window_stays_centred()
    {
        var sourceArea = Layouts.Right.WorkArea;
        var window = PixelRect.FromSize(sourceArea.Left + (sourceArea.Width - 800) / 2, sourceArea.Top + (sourceArea.Height - 600) / 2, 800, 600);

        var result = PlacementEngine.ComputeTarget(window, Layouts.Right, Layouts.Left, PlacementMode.KeepRelativePosition);

        var targetArea = Layouts.Left.WorkArea;
        Assert.Equal(targetArea.Left + (targetArea.Width - 800) / 2, result.Left);
        Assert.Equal(targetArea.Top + (targetArea.Height - 600) / 2, result.Top);
    }

    [Fact]
    public void Center_mode_centres_in_work_area()
    {
        var window = PixelRect.FromSize(1920, 0, 1000, 500);

        var result = PlacementEngine.ComputeTarget(window, Layouts.Right, Layouts.Left, PlacementMode.Center);

        Assert.Equal(PixelRect.FromSize(460, 266, 1000, 500), result);
    }

    [Fact]
    public void Window_larger_than_target_is_shrunk_in_proportion_to_fit()
    {
        var window = PixelRect.FromSize(1920, 0, 3000, 2000);

        var result = PlacementEngine.ComputeTarget(window, Layouts.HiDpiRight with { Scale = 1.0 }, Layouts.Left,
            PlacementMode.KeepRelativePosition);

        // 3840x2088 down to 1920x1032 is a factor of about 0.494, applied to both sides so the shape is kept.
        AssertInside(Layouts.Left.WorkArea, result);
        Assert.InRange(result.Width, 1480, 1486);
        Assert.InRange(result.Height, 985, 991);
    }

    [Fact]
    public void Size_is_kept_when_moving_to_a_monitor_with_different_scaling()
    {
        // Windows rescales the app itself after the move (like a manual drag), so we must not.
        var window = PixelRect.FromSize(100, 100, 600, 400);

        var result = PlacementEngine.ComputeTarget(window, Layouts.Left, Layouts.HiDpiRight, PlacementMode.KeepRelativePosition);

        Assert.Equal(600, result.Width);
        Assert.Equal(400, result.Height);
        AssertInside(Layouts.HiDpiRight.WorkArea, result);
    }

    [Theory]
    [InlineData(1.0, 1.0)]
    [InlineData(1.25, 1.0)]
    [InlineData(1.0, 1.25)]
    public void Size_is_kept_moving_from_1440p_to_1080p(double sourceScale, double targetScale)
    {
        var monitor1440p = new MonitorInfo(@"\\.\DISPLAY1", 1, new PixelRect(0, 0, 2560, 1440), new PixelRect(0, 0, 2560, 1392), true, sourceScale);
        var monitor1080p = new MonitorInfo(@"\\.\DISPLAY2", 2, new PixelRect(2560, 0, 4480, 1080), new PixelRect(2560, 0, 4480, 1032), false, targetScale);
        var window = PixelRect.FromSize(400, 200, 1200, 800);

        var result = PlacementEngine.ComputeTarget(window, monitor1440p, monitor1080p, PlacementMode.KeepRelativePosition);

        Assert.Equal(1200, result.Width);
        Assert.Equal(800, result.Height);
        AssertInside(monitor1080p.WorkArea, result);
    }

    [Fact]
    public void Window_too_big_for_a_smaller_monitor_shrinks_in_proportion_instead_of_filling_it()
    {
        var monitor1440p = new MonitorInfo(@"\\.\DISPLAY1", 1, new PixelRect(0, 0, 2560, 1440), new PixelRect(0, 0, 2560, 1392), true, 1.0);
        var monitor1080p = new MonitorInfo(@"\\.\DISPLAY2", 2, new PixelRect(2560, 0, 4480, 1080), new PixelRect(2560, 0, 4480, 1032), false, 1.0);
        var window = PixelRect.FromSize(280, 96, 2000, 1200); // about 78% of the 1440p work area

        var result = PlacementEngine.ComputeTarget(window, monitor1440p, monitor1080p, PlacementMode.KeepRelativePosition);

        Assert.InRange(result.Width, 1480, 1486);   // 2000 x (1032 / 1392)
        Assert.InRange(result.Height, 886, 894);    // 1200 x (1032 / 1392)
        AssertInside(monitor1080p.WorkArea, result);
    }

    [Fact]
    public void Window_partly_offscreen_is_clamped_into_target()
    {
        var window = PixelRect.FromSize(3500, 900, 800, 600); // hangs off the right and bottom

        var result = PlacementEngine.ComputeTarget(window, Layouts.Right, Layouts.Left, PlacementMode.KeepRelativePosition);

        AssertInside(Layouts.Left.WorkArea, result);
    }

    [Fact]
    public void Respects_taskbar_on_target()
    {
        var target = Layouts.Left with { WorkArea = new PixelRect(0, 60, 1920, 1080) }; // taskbar at the top
        var window = PixelRect.FromSize(1920, 0, 800, 600);

        var result = PlacementEngine.ComputeTarget(window, Layouts.Right, target, PlacementMode.KeepRelativePosition);

        Assert.True(result.Top >= 60);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1120, 432)] // bottom-right corner of the work area
    [InlineData(560, 216)]
    public void Result_always_fits_in_target(int offsetX, int offsetY)
    {
        var window = PixelRect.FromSize(1920 + offsetX, offsetY, 800, 600);
        var result = PlacementEngine.ComputeTarget(window, Layouts.Right, Layouts.HiDpiRight, PlacementMode.KeepRelativePosition);
        AssertInside(Layouts.HiDpiRight.WorkArea, result);
    }
}
