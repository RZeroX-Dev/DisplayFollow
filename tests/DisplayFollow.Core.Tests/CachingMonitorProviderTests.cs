namespace DisplayFollow.Core.Tests;

public class CachingMonitorProviderTests
{
    private sealed class CountingMonitors : IMonitorProvider
    {
        public int Calls { get; private set; }
        public List<MonitorInfo> Monitors { get; set; } = [.. Layouts.Dual];

        public IReadOnlyList<MonitorInfo> GetMonitors()
        {
            Calls++;
            return [.. Monitors];
        }
    }

    private readonly ManualTime _time = new();
    private readonly CountingMonitors _inner = new();

    private CachingMonitorProvider Create() => new(_inner, TimeSpan.FromSeconds(1), _time);

    [Fact]
    public void Repeated_reads_within_the_lifetime_ask_windows_once()
    {
        var provider = Create();

        for (var read = 0; read < 5; read++) provider.GetMonitors();

        Assert.Equal(1, _inner.Calls);
    }

    [Fact]
    public void Reads_after_the_lifetime_ask_windows_again()
    {
        var provider = Create();
        provider.GetMonitors();

        _time.Advance(TimeSpan.FromSeconds(2));
        provider.GetMonitors();

        Assert.Equal(2, _inner.Calls);
    }

    [Fact]
    public void Refresh_always_asks_windows_and_updates_what_later_reads_see()
    {
        var provider = Create();
        Assert.Equal(2, provider.GetMonitors().Count);

        _inner.Monitors = [Layouts.Left];
        Assert.Equal(2, provider.GetMonitors().Count); // still the cached layout

        Assert.Single(provider.Refresh());
        Assert.Single(provider.GetMonitors());
        Assert.Equal(2, _inner.Calls);
    }
}
