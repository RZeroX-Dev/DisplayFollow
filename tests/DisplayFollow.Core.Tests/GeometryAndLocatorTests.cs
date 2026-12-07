namespace DisplayFollow.Core.Tests;

public class GeometryTests
{
    [Fact]
    public void Contains_is_inclusive_of_left_top_and_exclusive_of_right_bottom()
    {
        var rect = new PixelRect(0, 0, 100, 50);
        Assert.True(rect.Contains(new PixelPoint(0, 0)));
        Assert.True(rect.Contains(new PixelPoint(99, 49)));
        Assert.False(rect.Contains(new PixelPoint(100, 10)));
        Assert.False(rect.Contains(new PixelPoint(10, 50)));
    }

    [Fact]
    public void Intersect_of_disjoint_rects_is_empty()
    {
        var first = new PixelRect(0, 0, 10, 10);
        var second = new PixelRect(20, 20, 30, 30);
        Assert.True(first.Intersect(second).IsEmpty);
        Assert.Equal(0, first.Intersect(second).Area);
    }

    [Fact]
    public void Intersect_returns_overlap()
    {
        var first = new PixelRect(0, 0, 100, 100);
        var second = new PixelRect(50, 25, 150, 75);
        Assert.Equal(new PixelRect(50, 25, 100, 75), first.Intersect(second));
    }

    [Fact]
    public void Distance_is_zero_inside_and_positive_outside()
    {
        var rect = new PixelRect(0, 0, 100, 100);
        Assert.Equal(0, rect.DistanceSquaredTo(new PixelPoint(50, 50)));
        Assert.Equal(100, rect.DistanceSquaredTo(new PixelPoint(109, 50))); // 10px right of the last column (99)
    }
}

public class MonitorLocatorTests
{
    [Fact]
    public void FromPoint_finds_containing_monitor()
    {
        Assert.Equal(Layouts.Right, MonitorLocator.FromPoint(Layouts.Dual, new PixelPoint(2500, 500)));
        Assert.Equal(Layouts.Left, MonitorLocator.FromPoint(Layouts.Dual, new PixelPoint(1919, 500)));
    }

    [Fact]
    public void FromPoint_outside_every_monitor_returns_nearest()
    {
        // Below the right-hand monitor.
        Assert.Equal(Layouts.Right, MonitorLocator.FromPoint(Layouts.Dual, new PixelPoint(3000, 1500)));
    }

    [Fact]
    public void FromPoint_with_no_monitors_returns_null()
    {
        Assert.Null(MonitorLocator.FromPoint([], new PixelPoint(0, 0)));
    }

    [Fact]
    public void FromRect_picks_monitor_with_largest_overlap()
    {
        // 300px on the left monitor, 500px on the right.
        var window = new PixelRect(1620, 100, 2420, 600);
        Assert.Equal(Layouts.Right, MonitorLocator.FromRect(Layouts.Dual, window));
    }

    [Fact]
    public void FromRect_offscreen_falls_back_to_nearest_to_centre()
    {
        var window = new PixelRect(-900, 200, -100, 600);
        Assert.Equal(Layouts.Left, MonitorLocator.FromRect(Layouts.Dual, window));
    }

    [Fact]
    public void Number_orders_left_to_right_regardless_of_enumeration_order()
    {
        var rightMonitor = Layouts.Right with { Number = 0 };
        var leftMonitor = Layouts.Left with { Number = 0 };
        var numbered = MonitorLocator.Number([rightMonitor, leftMonitor]);

        Assert.Equal(@"\\.\DISPLAY1", numbered[0].DeviceName);
        Assert.Equal(1, numbered[0].Number);
        Assert.Equal(2, numbered[1].Number);
    }

    [Fact]
    public void Number_handles_monitor_left_of_primary()
    {
        var primary = Layouts.Left with { Number = 0 };
        var leftOfPrimary = new MonitorInfo(@"\\.\DISPLAY9", 0,
            new PixelRect(-2560, 0, 0, 1440), new PixelRect(-2560, 0, 0, 1392), false);

        var numbered = MonitorLocator.Number([primary, leftOfPrimary]);

        Assert.Equal(@"\\.\DISPLAY9", numbered.Single(monitor => monitor.Number == 1).DeviceName);
    }

    [Fact]
    public void ByDeviceName_is_case_insensitive_and_null_safe()
    {
        Assert.Equal(Layouts.Right, MonitorLocator.ByDeviceName(Layouts.Dual, @"\\.\display2"));
        Assert.Null(MonitorLocator.ByDeviceName(Layouts.Dual, null));
        Assert.Null(MonitorLocator.ByDeviceName(Layouts.Dual, "nope"));
    }
}
