using Microsoft.Extensions.Logging;

namespace DisplayFollow.Core.Tests;

public class WindowRouterTests
{
    private const int OwnPid = 999;

    private readonly FakeMonitors _monitors = new();
    private readonly FakeCursor _cursor = new();
    private readonly FakeWindows _windows = new();
    private readonly ManualTime _time = new();
    private readonly FollowSettings _settings = new();
    private readonly WindowRouter _router;

    // Where apps "remember" opening: on the right-hand monitor.
    private static readonly PixelRect OnRight = PixelRect.FromSize(1920 + 200, 100, 800, 600);
    private static readonly PixelRect OnLeft = PixelRect.FromSize(200, 100, 800, 600);

    public WindowRouterTests()
    {
        _router = new WindowRouter(_settings, _monitors, _cursor, _windows, new LaunchIntentTracker(_time), _time, ownProcessId: OwnPid);
    }

    [Fact]
    public void Moves_window_to_monitor_where_app_was_launched()
    {
        _cursor.MoveTo(Layouts.Left);
        _router.OnProcessStarted(1234, 1, "notepad");
        _cursor.MoveTo(Layouts.Right);               // user moved the mouse away before the window appeared
        _windows.Add(1, OnRight, processId: 1234);

        var decision = _router.OnWindowShown(1);

        Assert.Equal(RoutingOutcome.Moved, decision.Outcome);
        Assert.Equal(Layouts.Left, decision.To);
        Assert.Equal(Layouts.Right, decision.From);
        var (_, movedBounds, _) = Assert.Single(_windows.Moves);
        Assert.Equal(OnLeft, movedBounds);
    }

    [Fact]
    public void Falls_back_to_cursor_when_launch_was_not_seen()
    {
        _cursor.MoveTo(Layouts.Left);
        _windows.Add(1, OnRight);

        var decision = _router.OnWindowShown(1);

        Assert.Equal(RoutingOutcome.Moved, decision.Outcome);
        Assert.Equal(Layouts.Left, decision.To);
        Assert.Contains("mouse", decision.Detail);
    }

    [Fact]
    public void Cursor_mode_ignores_launch_history()
    {
        _settings.TargetSource = TargetSource.CursorWhenShown;
        _cursor.MoveTo(Layouts.Left);
        _router.OnProcessStarted(1234, 1, "notepad");
        _cursor.MoveTo(Layouts.Right);
        _windows.Add(1, OnLeft, processId: 1234);

        var decision = _router.OnWindowShown(1);

        Assert.Equal(Layouts.Right, decision.To);
    }

    [Fact]
    public void Last_active_window_mode_uses_focused_window_monitor()
    {
        _settings.TargetSource = TargetSource.LastActiveWindow;
        _windows.Add(10, OnLeft, process: "explorer", processId: 50);
        _router.OnForegroundChanged(10);
        _cursor.MoveTo(Layouts.Right);
        _windows.Add(1, OnRight, processId: 1234);

        var decision = _router.OnWindowShown(1);

        Assert.Equal(Layouts.Left, decision.To);
    }

    [Fact]
    public void Leaves_window_alone_when_already_on_target()
    {
        _cursor.MoveTo(Layouts.Left);
        _windows.Add(1, OnLeft);

        var decision = _router.OnWindowShown(1);

        Assert.Equal(RoutingOutcome.Skipped, decision.Outcome);
        Assert.Equal(SkipReason.AlreadyOnTarget, decision.Reason);
        Assert.Empty(_windows.Moves);
    }

    [Fact]
    public void Does_nothing_when_disabled()
    {
        _settings.Enabled = false;
        _cursor.MoveTo(Layouts.Left);
        _windows.Add(1, OnRight);

        var decision = _router.OnWindowShown(1);

        Assert.Equal(SkipReason.Disabled, decision.Reason);
        Assert.Empty(_windows.Moves);
    }

    [Fact]
    public void Each_window_is_handled_only_once()
    {
        _cursor.MoveTo(Layouts.Left);
        _windows.Add(1, OnRight);

        _router.OnWindowShown(1);
        _windows.Windows[1] = _windows.Windows[1] with { Bounds = OnRight }; // user drags it back deliberately
        var second = _router.OnWindowShown(1);

        Assert.Equal(SkipReason.AlreadyHandled, second.Reason);
        Assert.Single(_windows.Moves);
    }

    [Fact]
    public void Handle_is_forgotten_when_window_is_destroyed()
    {
        _cursor.MoveTo(Layouts.Left);
        _windows.Add(1, OnRight);
        _router.OnWindowShown(1);

        _router.OnWindowDestroyed(1);
        _windows.Add(1, OnRight); // Windows reuses the handle for a new window

        Assert.Equal(RoutingOutcome.Moved, _router.OnWindowShown(1).Outcome);
    }

    [Fact]
    public void Ineligible_window_is_not_marked_handled()
    {
        _cursor.MoveTo(Layouts.Left);
        var window = _windows.Add(1, OnRight);
        _windows.Windows[1] = window with { IsCloaked = true };

        Assert.Equal(SkipReason.NotEligible, _router.OnWindowShown(1).Reason);

        _windows.Windows[1] = window; // the app uncloaks it later
        Assert.Equal(RoutingOutcome.Moved, _router.OnWindowShown(1).Outcome);
    }

    [Fact]
    public void Ignores_own_windows()
    {
        _windows.Add(1, OnRight, processId: OwnPid);
        _cursor.MoveTo(Layouts.Left);

        Assert.Equal(SkipReason.OwnWindow, _router.OnWindowShown(1).Reason);
    }

    [Fact]
    public void Single_monitor_is_a_noop()
    {
        _monitors.Monitors = [Layouts.Left];
        _windows.Add(1, OnLeft);

        Assert.Equal(SkipReason.SingleMonitor, _router.OnWindowShown(1).Reason);
    }

    [Fact]
    public void Minimized_windows_are_left_alone()
    {
        _cursor.MoveTo(Layouts.Left);
        _windows.Add(1, OnRight, state: WindowShowState.Minimized);

        Assert.Equal(SkipReason.Minimized, _router.OnWindowShown(1).Reason);
    }

    [Fact]
    public void Maximized_state_is_passed_to_the_move()
    {
        _cursor.MoveTo(Layouts.Left);
        _windows.Add(1, Layouts.Right.WorkArea, state: WindowShowState.Maximized);

        _router.OnWindowShown(1);

        Assert.Equal(WindowShowState.Maximized, _windows.Moves.Single().State);
        Assert.Equal(Layouts.Left.WorkArea, _windows.Moves.Single().Bounds);
    }

    [Fact]
    public void Ignore_rule_skips_matching_app()
    {
        _settings.Rules.Add(new AppRule { ProcessPattern = "obs*", Action = RuleAction.Ignore });
        _cursor.MoveTo(Layouts.Left);
        _windows.Add(1, OnRight, process: "obs64");

        var decision = _router.OnWindowShown(1);

        Assert.Equal(SkipReason.IgnoredByRule, decision.Reason);
        Assert.Empty(_windows.Moves);
    }

    [Fact]
    public void Always_on_monitor_rule_overrides_launch_monitor()
    {
        _settings.Rules.Add(new AppRule { ProcessPattern = "spotify", Action = RuleAction.AlwaysOnMonitor, MonitorNumber = 2 });
        _cursor.MoveTo(Layouts.Left);
        _windows.Add(1, OnLeft, process: "Spotify");

        var decision = _router.OnWindowShown(1);

        Assert.Equal(RoutingOutcome.Moved, decision.Outcome);
        Assert.Equal(Layouts.Right, decision.To);
    }

    [Fact]
    public void Rule_for_disconnected_monitor_falls_back_to_launch_monitor()
    {
        _settings.Rules.Add(new AppRule { ProcessPattern = "spotify", Action = RuleAction.AlwaysOnMonitor, MonitorNumber = 3 });
        _cursor.MoveTo(Layouts.Left);
        _windows.Add(1, OnRight, process: "spotify");

        Assert.Equal(Layouts.Left, _router.OnWindowShown(1).To);
    }

    [Fact]
    public void Refused_move_of_elevated_app_is_reported_with_admin_hint()
    {
        _windows.RefuseMoves = true;
        _cursor.MoveTo(Layouts.Left);
        var window = _windows.Add(1, OnRight);
        _windows.Windows[1] = window with { IsElevated = true };

        var decision = _router.OnWindowShown(1);

        Assert.Equal(RoutingOutcome.Failed, decision.Outcome);
        Assert.Contains("administrator", decision.Detail);
    }

    [Fact]
    public void Window_that_jumps_back_is_moved_again_once()
    {
        _cursor.MoveTo(Layouts.Left);
        _windows.Add(1, OnRight);
        _router.OnWindowShown(1);

        // The app restores its saved position on monitor 2 a moment later.
        _time.Advance(TimeSpan.FromMilliseconds(300));
        _windows.Windows[1] = _windows.Windows[1] with { Bounds = OnRight };
        var again = _router.OnWindowMoved(1);

        Assert.NotNull(again);
        Assert.Equal(RoutingOutcome.Moved, again!.Outcome);
        Assert.Equal(2, _windows.Moves.Count);

        // A second jump is respected: the app (or user) clearly wants it there.
        _windows.Windows[1] = _windows.Windows[1] with { Bounds = OnRight };
        Assert.Null(_router.OnWindowMoved(1));
        Assert.Equal(2, _windows.Moves.Count);
    }

    [Fact]
    public void Moves_after_settle_window_are_left_alone()
    {
        _cursor.MoveTo(Layouts.Left);
        _windows.Add(1, OnRight);
        _router.OnWindowShown(1);

        _time.Advance(TimeSpan.FromMilliseconds(_settings.SettleWindowMs + 1));
        _windows.Windows[1] = _windows.Windows[1] with { Bounds = OnRight }; // user drags it over

        Assert.Null(_router.OnWindowMoved(1));
        Assert.Single(_windows.Moves);
    }

    [Fact]
    public void Moving_within_target_monitor_is_not_corrected()
    {
        _cursor.MoveTo(Layouts.Left);
        _windows.Add(1, OnRight);
        _router.OnWindowShown(1);

        _windows.Windows[1] = _windows.Windows[1] with { Bounds = PixelRect.FromSize(50, 50, 800, 600) };

        Assert.Null(_router.OnWindowMoved(1));
    }

    [Fact]
    public void Routed_event_fires_for_every_decision()
    {
        var seen = new List<RoutingDecision>();
        _router.Routed += seen.Add;
        _cursor.MoveTo(Layouts.Left);
        _windows.Add(1, OnRight);
        _windows.Add(2, OnLeft);

        _router.OnWindowShown(1);
        _router.OnWindowShown(2);
        _router.OnWindowShown(3); // unknown handle

        Assert.Equal(3, seen.Count);
        Assert.Equal(RoutingOutcome.Moved, seen[0].Outcome);
        Assert.Equal(SkipReason.AlreadyOnTarget, seen[1].Reason);
        Assert.Equal(SkipReason.WindowGone, seen[2].Reason);
    }

    [Fact]
    public void Our_own_moves_do_not_count_as_user_focus()
    {
        _settings.TargetSource = TargetSource.LastActiveWindow;
        _windows.Add(10, OnLeft, process: "explorer", processId: 50);
        _router.OnForegroundChanged(10);       // user is working on monitor 1

        _windows.Add(1, OnRight, processId: 1234);
        _router.OnWindowShown(1);              // moved to monitor 1
        _router.OnForegroundChanged(1);        // the moved window takes focus — must not change anything odd

        _windows.Add(2, OnRight, processId: 1235);
        Assert.Equal(Layouts.Left, _router.OnWindowShown(2).To);
    }
    // ---- Logging ----------------------------------------------------------------------------

    private (WindowRouter Router, CapturingLogger Log) RouterLoggingAt(LogLevel level)
    {
        var log = new CapturingLogger(level);
        var router = new WindowRouter(_settings, _monitors, _cursor, _windows, new LaunchIntentTracker(_time), _time, log, OwnPid);
        return (router, log);
    }

    [Fact]
    public void Moved_window_is_logged_by_app_name_without_its_title()
    {
        var (router, log) = RouterLoggingAt(LogLevel.Information);
        _cursor.MoveTo(Layouts.Left);
        _windows.Add(1, OnRight, title: "Salary review.docx");

        router.OnWindowShown(1);

        var (level, message) = Assert.Single(log.Entries);
        Assert.Equal(LogLevel.Information, level);
        Assert.Contains("Moved notepad", message);
        Assert.DoesNotContain("Salary", message);
    }

    [Fact]
    public void Debug_log_includes_the_window_title()
    {
        var (router, log) = RouterLoggingAt(LogLevel.Debug);
        _cursor.MoveTo(Layouts.Left);
        _windows.Add(1, OnRight, title: "Quarterly notes");

        router.OnWindowShown(1);

        Assert.Contains(log.Entries, entry => entry.Message.Contains("notepad \"Quarterly notes\""));
    }

    [Fact]
    public void Long_titles_are_shortened_in_the_debug_log()
    {
        var (router, log) = RouterLoggingAt(LogLevel.Debug);
        _cursor.MoveTo(Layouts.Left);
        _windows.Add(1, OnRight, title: new string('a', 100));

        router.OnWindowShown(1);

        var message = Assert.Single(log.Entries, entry => entry.Level == LogLevel.Information).Message;
        Assert.Contains(new string('a', 57) + "...\"", message);
        Assert.DoesNotContain(new string('a', 58), message);
    }

    [Fact]
    public void Failed_move_is_logged_as_a_warning()
    {
        var (router, log) = RouterLoggingAt(LogLevel.Warning);
        _windows.RefuseMoves = true;
        _cursor.MoveTo(Layouts.Left);
        _windows.Add(1, OnRight);

        router.OnWindowShown(1);

        var (level, message) = Assert.Single(log.Entries);
        Assert.Equal(LogLevel.Warning, level);
        Assert.Contains("Couldn't move notepad", message);
    }

    [Fact]
    public void Window_left_alone_is_only_logged_when_debugging()
    {
        _cursor.MoveTo(Layouts.Left);
        _windows.Add(1, OnLeft);

        var (quiet, quietLog) = RouterLoggingAt(LogLevel.Information);
        quiet.OnWindowShown(1);
        Assert.Empty(quietLog.Entries);

        var (verbose, verboseLog) = RouterLoggingAt(LogLevel.Debug);
        _windows.Add(2, OnLeft);
        verbose.OnWindowShown(2);
        var (level, message) = Assert.Single(verboseLog.Entries);
        Assert.Equal(LogLevel.Debug, level);
        Assert.Contains("Left notepad \"Untitled\" alone", message);
    }

    [Fact]
    public void Windows_that_never_qualified_are_only_logged_at_trace()
    {
        var (router, log) = RouterLoggingAt(LogLevel.Debug);
        router.OnWindowShown(42);                  // no such window
        Assert.Empty(log.Entries);

        var (tracing, traceLog) = RouterLoggingAt(LogLevel.Trace);
        tracing.OnWindowShown(42);
        var (level, message) = Assert.Single(traceLog.Entries);
        Assert.Equal(LogLevel.Trace, level);
        Assert.StartsWith("Skipped ?:", message);
    }

    [Fact]
    public void Process_start_is_logged_when_debugging()
    {
        var (router, log) = RouterLoggingAt(LogLevel.Debug);
        _cursor.MoveTo(Layouts.Left);

        router.OnProcessStarted(1234, 1, "notepad");

        var message = Assert.Single(log.Entries).Message;
        Assert.Contains("notepad", message);
        Assert.Contains("1234", message);
        Assert.Contains("Monitor 1", message);
    }

    [Fact]
    public void Process_start_is_ignored_when_no_monitors_are_known()
    {
        var (router, log) = RouterLoggingAt(LogLevel.Debug);
        _monitors.Monitors.Clear();

        router.OnProcessStarted(1234, 1, "notepad");

        Assert.Empty(log.Entries);
    }

    // ---- Housekeeping -----------------------------------------------------------------------

    [Fact]
    public void Expired_placements_are_forgotten_once_many_have_piled_up()
    {
        _cursor.MoveTo(Layouts.Left);
        for (var handle = 1; handle <= 64; handle++)
        {
            _windows.Add(handle, OnRight);
            Assert.Equal(RoutingOutcome.Moved, _router.OnWindowShown(handle).Outcome);
        }

        // The user drags window 1 back to the right-hand monitor much later.
        _time.Advance(TimeSpan.FromSeconds(10));
        _windows.Windows[1] = _windows.Windows[1] with { Bounds = OnRight };

        // The next move clears out every placement older than the settle window.
        _windows.Add(100, OnRight);
        _router.OnWindowShown(100);

        // Window 1 is no longer treated as "one of our own moves", so focusing it counts as user focus.
        _settings.TargetSource = TargetSource.LastActiveWindow;
        _router.OnForegroundChanged(1);
        _windows.Add(101, OnLeft);

        Assert.Equal(Layouts.Right, _router.OnWindowShown(101).To);
    }

    [Fact]
    public void Recent_placements_are_kept_until_the_settle_window_ends()
    {
        _cursor.MoveTo(Layouts.Left);
        for (var handle = 1; handle <= 64; handle++)
        {
            _windows.Add(handle, OnRight);
            _router.OnWindowShown(handle);
        }

        _windows.Windows[1] = _windows.Windows[1] with { Bounds = OnRight };
        _windows.Add(100, OnRight);
        _router.OnWindowShown(100);                // still inside the settle window: nothing is pruned

        _settings.TargetSource = TargetSource.LastActiveWindow;
        _router.OnForegroundChanged(1);            // ignored: window 1 is still one of our own moves
        _windows.Add(101, OnLeft);

        Assert.Equal(SkipReason.AlreadyOnTarget, _router.OnWindowShown(101).Reason);
    }
}
