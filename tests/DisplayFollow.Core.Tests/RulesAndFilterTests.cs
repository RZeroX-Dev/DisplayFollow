namespace DisplayFollow.Core.Tests;

public class RuleTests
{
    private static WindowSnapshot Window(string process, string title = "") =>
        new(1, 1, process, title, "Cls", PixelRect.FromSize(0, 0, 800, 600), WindowShowState.Normal);

    [Theory]
    [InlineData("chrome", "chrome", true)]
    [InlineData("chrome.exe", "chrome", true)]
    [InlineData("CHROME", "chrome", true)]
    [InlineData("chrome", "Chrome.EXE", true)]
    [InlineData("steam*", "steamwebhelper", true)]
    [InlineData("*helper", "steamwebhelper", true)]
    [InlineData("note?ad", "notepad", true)]
    [InlineData("chrome", "chromedriver", false)]
    [InlineData("steam*", "notsteam", false)]
    [InlineData("*", "anything", true)]
    [InlineData("a*b*c", "aXXbYYc", true)]
    [InlineData("a*b*c", "aXXbYY", false)]
    [InlineData("*ab", "aabab", true)]     // the star has to give characters back and retry
    [InlineData("a**b", "ab", true)]
    [InlineData("code*", "code", true)]
    [InlineData("?", "ab", false)]
    [InlineData("note?ad", "noteXXad", false)]
    public void Process_pattern_matching(string pattern, string process, bool expected)
    {
        var rule = new AppRule { ProcessPattern = pattern };
        Assert.Equal(expected, rule.Matches(process, ""));
    }

    [Fact]
    public void Pattern_special_characters_are_literal()
    {
        var rule = new AppRule { ProcessPattern = "app(x86)" };
        Assert.True(rule.Matches("app(x86)", ""));
        Assert.False(rule.Matches("appx86", ""));
    }

    [Fact]
    public void Title_filter_is_case_insensitive_substring()
    {
        var rule = new AppRule { ProcessPattern = "code", TitleContains = "readme" };
        Assert.True(rule.Matches("Code", "README.md - Visual Studio Code"));
        Assert.False(rule.Matches("Code", "Program.cs - Visual Studio Code"));
    }

    [Fact]
    public void Disabled_or_empty_rules_never_match()
    {
        Assert.False(new AppRule { ProcessPattern = "notepad", IsEnabled = false }.Matches("notepad", ""));
        Assert.False(new AppRule { ProcessPattern = "  " }.Matches("notepad", ""));
    }

    [Fact]
    public void First_matching_rule_wins()
    {
        var rules = new[]
        {
            new AppRule { ProcessPattern = "notepad", IsEnabled = false, Action = RuleAction.Ignore },
            new AppRule { ProcessPattern = "note*", Action = RuleAction.AlwaysOnMonitor, MonitorNumber = 2 },
            new AppRule { ProcessPattern = "notepad", Action = RuleAction.Ignore },
        };

        var match = RuleEngine.Match(rules, Window("notepad"));

        Assert.NotNull(match);
        Assert.Equal(RuleAction.AlwaysOnMonitor, match!.Action);
    }

    [Fact]
    public void No_match_returns_null()
    {
        Assert.Null(RuleEngine.Match([new AppRule { ProcessPattern = "x" }], Window("y")));
    }
}

public class WindowFilterTests
{
    private static WindowSnapshot Normal() =>
        new(1, 1, "notepad", "Untitled", "Notepad", PixelRect.FromSize(100, 100, 800, 600), WindowShowState.Normal);

    [Fact]
    public void Ordinary_app_window_is_candidate()
    {
        Assert.True(WindowFilter.IsCandidate(Normal(), out _));
    }

    // Each case is named by a string, because WindowSnapshot is not serializable and Test Explorer
    // would otherwise show all the rows as one test.
    public static TheoryData<string> Rejected() =>
    [
        "invisible",
        "tool window",
        "owned dialog",
        "cloaked",
        "child",
        "tiny",
        "taskbar",
        "secondary taskbar",
        "start menu",
    ];

    private static WindowSnapshot RejectedWindow(string because) => because switch
    {
        "invisible" => Normal() with { IsVisible = false },
        "tool window" => Normal() with { IsToolWindow = true },
        "owned dialog" => Normal() with { HasOwner = true },
        "cloaked" => Normal() with { IsCloaked = true },
        "child" => Normal() with { IsChild = true },
        "tiny" => Normal() with { Bounds = PixelRect.FromSize(0, 0, 20, 20) },
        "taskbar" => Normal() with { ClassName = "Shell_TrayWnd" },
        "secondary taskbar" => Normal() with { ClassName = "shell_secondarytraywnd" },
        "start menu" => Normal() with { ProcessName = "StartMenuExperienceHost" },
        _ => throw new ArgumentOutOfRangeException(nameof(because), because, "Unknown test case."),
    };

    [Theory]
    [MemberData(nameof(Rejected))]
    public void Shell_and_auxiliary_windows_are_rejected(string because)
    {
        Assert.False(WindowFilter.IsCandidate(RejectedWindow(because), out var reason), because);
        Assert.False(string.IsNullOrEmpty(reason));
    }
}

public class LaunchIntentTrackerTests
{
    private readonly ManualTime _time = new();

    [Fact]
    public void Resolves_recent_launch()
    {
        var tracker = new LaunchIntentTracker(_time);
        tracker.RecordLaunch(100, 4, "M1");
        Assert.Equal("M1", tracker.Resolve(100));
    }

    [Fact]
    public void Unknown_process_resolves_to_null()
    {
        Assert.Null(new LaunchIntentTracker(_time).Resolve(42));
    }

    [Fact]
    public void Expired_launch_is_ignored()
    {
        var tracker = new LaunchIntentTracker(_time) { Lifetime = TimeSpan.FromSeconds(10) };
        tracker.RecordLaunch(100, 4, "M1");
        _time.Advance(TimeSpan.FromSeconds(11));
        Assert.Null(tracker.Resolve(100));
    }

    [Fact]
    public void Child_of_launcher_resolves_to_where_launcher_was_clicked()
    {
        var tracker = new LaunchIntentTracker(_time);
        tracker.RecordLaunch(200, 1, "M1");           // launcher clicked on monitor 1 (parent is explorer, untracked)
        _time.Advance(TimeSpan.FromSeconds(5));
        tracker.RecordLaunch(300, 200, "M2");         // mouse has moved to monitor 2 by the time the real app starts

        Assert.Equal("M1", tracker.Resolve(300));
    }

    [Fact]
    public void Stale_parent_does_not_override_fresh_child()
    {
        var tracker = new LaunchIntentTracker(_time) { Lifetime = TimeSpan.FromSeconds(30) };
        tracker.RecordLaunch(200, 1, "M1");           // e.g. a terminal started long ago
        _time.Advance(TimeSpan.FromMinutes(5));
        tracker.RecordLaunch(300, 200, "M2");

        Assert.Equal("M2", tracker.Resolve(300));
    }

    [Fact]
    public void Parent_walk_is_bounded_and_survives_cycles()
    {
        var tracker = new LaunchIntentTracker(_time) { MaxParentHops = 3 };
        tracker.RecordLaunch(1, 2, "A");
        tracker.RecordLaunch(2, 1, "B"); // cycle

        var result = tracker.Resolve(1);

        Assert.True(result is "A" or "B");
    }

    [Fact]
    public void Prune_removes_only_expired_entries()
    {
        var tracker = new LaunchIntentTracker(_time) { Lifetime = TimeSpan.FromSeconds(10) };
        tracker.RecordLaunch(1, 0, "A");
        _time.Advance(TimeSpan.FromSeconds(8));
        tracker.RecordLaunch(2, 0, "B");
        _time.Advance(TimeSpan.FromSeconds(5));

        tracker.Prune();

        Assert.Equal(1, tracker.Count);
        Assert.Equal("B", tracker.Resolve(2));
    }
}
