using Microsoft.Extensions.Logging;

namespace DisplayFollow.Core.Tests;

/// <summary>Common two-monitor layouts used across tests.</summary>
internal static class Layouts
{
    // Two 1920x1080 side by side, taskbar 48px on each.
    public static readonly MonitorInfo Left = new(@"\\.\DISPLAY1", 1,
        new PixelRect(0, 0, 1920, 1080), new PixelRect(0, 0, 1920, 1032), IsPrimary: true);

    public static readonly MonitorInfo Right = new(@"\\.\DISPLAY2", 2,
        new PixelRect(1920, 0, 3840, 1080), new PixelRect(1920, 0, 3840, 1032), IsPrimary: false);

    // A 4K 150% display to the right of a 1080p 100% one.
    public static readonly MonitorInfo HiDpiRight = new(@"\\.\DISPLAY3", 2,
        new PixelRect(1920, 0, 5760, 2160), new PixelRect(1920, 0, 5760, 2088), IsPrimary: false, Scale: 1.5);

    public static IReadOnlyList<MonitorInfo> Dual => [Left, Right];
}

internal sealed class FakeMonitors : IMonitorProvider
{
    public List<MonitorInfo> Monitors { get; set; } = [.. Layouts.Dual];
    public IReadOnlyList<MonitorInfo> GetMonitors() => Monitors;
}

internal sealed class FakeCursor : ICursorProvider
{
    public PixelPoint Position { get; set; } = new(100, 100);
    public PixelPoint GetCursorPosition() => Position;

    public void MoveTo(MonitorInfo monitor) => Position = monitor.Bounds.Center;
}

internal sealed class FakeWindows : IWindowApi
{
    public Dictionary<nint, WindowSnapshot> Windows { get; } = [];
    public List<(nint Handle, PixelRect Bounds, WindowShowState State)> Moves { get; } = [];
    public bool RefuseMoves { get; set; }

    public WindowSnapshot? GetSnapshot(nint handle) => Windows.GetValueOrDefault(handle);

    public bool MoveWindow(nint handle, PixelRect bounds, WindowShowState state)
    {
        if (RefuseMoves) return false;
        Moves.Add((handle, bounds, state));
        if (Windows.TryGetValue(handle, out var window))
            Windows[handle] = window with { Bounds = bounds };
        return true;
    }

    public WindowSnapshot Add(nint handle, PixelRect bounds, string process = "notepad", int processId = 1234,
        WindowShowState state = WindowShowState.Normal, string title = "Untitled")
    {
        var window = new WindowSnapshot(handle, processId, process, title, "Notepad", bounds, state);
        Windows[handle] = window;
        return window;
    }
}

internal sealed class ManualTime : TimeProvider
{
    private DateTimeOffset _now = new(2026, 12, 5, 9, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => _now;
    public void Advance(TimeSpan amount) => _now += amount;
}

/// <summary>Records what the router logs, honouring a minimum level the way a real logger does.</summary>
internal sealed class CapturingLogger(LogLevel minimum) : ILogger<WindowRouter>
{
    public List<(LogLevel Level, string Message)> Entries { get; } = [];

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => logLevel >= minimum;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (IsEnabled(logLevel)) Entries.Add((logLevel, formatter(state, exception)));
    }
}
