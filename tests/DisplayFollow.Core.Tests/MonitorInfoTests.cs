namespace DisplayFollow.Core.Tests;

public class MonitorInfoTests
{
    [Fact]
    public void Labels_use_the_monitor_number_and_name()
    {
        var monitor = Layouts.Right with { FriendlyName = "ROG PG279Q" };

        Assert.Equal("Monitor 2", monitor.DisplayLabel);
        Assert.Equal("Monitor 2 (ROG PG279Q)", monitor.LongLabel);
    }

    [Fact]
    public void Name_falls_back_to_a_generic_label()
    {
        Assert.Equal("Display 2", Layouts.Right.Name);
        Assert.Equal("Monitor 2 (Display 2)", Layouts.Right.LongLabel);
    }
}
