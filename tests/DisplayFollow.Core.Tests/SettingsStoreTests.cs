namespace DisplayFollow.Core.Tests;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "DisplayFollowTests", Guid.NewGuid().ToString("N"));
    private string FilePath => Path.Combine(_dir, "settings.json");

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    [Fact]
    public void Missing_file_gives_defaults()
    {
        var settings = new SettingsStore(FilePath).Load();

        Assert.True(settings.Enabled);
        Assert.Equal(TargetSource.LaunchPoint, settings.TargetSource);
        Assert.Empty(settings.Rules);
    }

    [Fact]
    public void Round_trips_all_values()
    {
        var store = new SettingsStore(FilePath);
        var original = new FollowSettings
        {
            Enabled = false,
            TargetSource = TargetSource.LastActiveWindow,
            PlacementMode = PlacementMode.Center,
            MoveDelayMs = 300,
            SettleWindowMs = 2000,
            CloseToTray = false,
            LogLevel = LogVerbosity.Debug,
            Rules =
            {
                new AppRule { ProcessPattern = "steam*", Action = RuleAction.AlwaysOnMonitor, MonitorNumber = 2 },
                new AppRule { ProcessPattern = "obs64", Action = RuleAction.Ignore, IsEnabled = false, TitleContains = "Projector" },
            },
        };

        store.Save(original);
        var loaded = store.Load();

        Assert.False(loaded.Enabled);
        Assert.Equal(TargetSource.LastActiveWindow, loaded.TargetSource);
        Assert.Equal(PlacementMode.Center, loaded.PlacementMode);
        Assert.Equal(300, loaded.MoveDelayMs);
        Assert.Equal(2000, loaded.SettleWindowMs);
        Assert.False(loaded.CloseToTray);
        Assert.Equal(LogVerbosity.Debug, loaded.LogLevel);
        Assert.Equal(2, loaded.Rules.Count);
        Assert.Equal("steam*", loaded.Rules[0].ProcessPattern);
        Assert.Equal(2, loaded.Rules[0].MonitorNumber);
        Assert.Equal(RuleAction.Ignore, loaded.Rules[1].Action);
        Assert.Equal("Projector", loaded.Rules[1].TitleContains);
        Assert.False(loaded.Rules[1].IsEnabled);
    }

    [Fact]
    public void Enums_are_saved_as_readable_strings()
    {
        var store = new SettingsStore(FilePath);
        store.Save(new FollowSettings { TargetSource = TargetSource.CursorWhenShown });

        Assert.Contains("\"CursorWhenShown\"", File.ReadAllText(FilePath));
    }

    [Fact]
    public void Corrupt_file_is_backed_up_and_defaults_returned()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, "{ this is not json");

        var settings = new SettingsStore(FilePath).Load();

        Assert.True(settings.Enabled);
        Assert.Single(Directory.GetFiles(_dir, "settings.json.corrupt-*"));
    }

    [Fact]
    public void Out_of_range_values_are_clamped()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(FilePath, """
            { "moveDelayMs": -50, "settleWindowMs": 999999,
              "rules": [ { "processPattern": "  app  ", "monitorNumber": 0 } ] }
            """);

        var settings = new SettingsStore(FilePath).Load();

        Assert.Equal(0, settings.MoveDelayMs);
        Assert.Equal(10000, settings.SettleWindowMs);
        Assert.Equal("app", settings.Rules[0].ProcessPattern);
        Assert.Equal(1, settings.Rules[0].MonitorNumber);
    }

    [Fact]
    public void Clone_is_deep()
    {
        var original = new FollowSettings { Rules = { new AppRule { ProcessPattern = "x" } } };
        var copy = original.Clone();
        copy.Rules[0].ProcessPattern = "y";
        copy.Rules.Add(new AppRule());

        Assert.Equal("x", original.Rules[0].ProcessPattern);
        Assert.Single(original.Rules);
    }
}
