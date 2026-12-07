
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DisplayFollow.Core;
using DisplayFollow.Services;
using System.Collections.ObjectModel;

namespace DisplayFollow.ViewModels;

/// <summary>One connected display, shown in the legend under the monitor map.</summary>
public sealed record MonitorCard(int Number, string Name, string Details, bool IsPrimary)
{
    public string NumberText => Number.ToString();

    public static MonitorCard From(MonitorInfo monitor) => new(
        monitor.Number,
        monitor.Name,
        $"{monitor.Bounds.Width} × {monitor.Bounds.Height} at {monitor.Scale * 100:0}%",
        monitor.IsPrimary);
}

/// <summary>One row in the "recent moves" list.</summary>
public sealed class MoveItem
{
    public required string App { get; init; }
    public required string Title { get; init; }
    public int FromNumber { get; init; }
    public int ToNumber { get; init; }
    public required string FromLabel { get; init; }
    public required string ToLabel { get; init; }
    public required string FromName { get; init; }
    public required string ToName { get; init; }
    public required string Time { get; init; }
    public required string Detail { get; init; }
    public bool Failed { get; init; }
    public bool IsElevated { get; init; }
    public bool Succeeded => !Failed;

    public static MoveItem From(RoutingDecision decision)
    {
        var fromName = decision.From?.Name ?? "an unknown monitor";
        var toName = decision.To?.Name ?? "an unknown monitor";
        var reason = decision.Detail.TrimEnd('.');

        return new MoveItem
        {
            App = decision.Window?.DisplayName ?? "Unknown application",
            Title = string.IsNullOrWhiteSpace(decision.Window?.Title) ? "Untitled window" : decision.Window!.Title,
            FromNumber = decision.From?.Number ?? 0,
            ToNumber = decision.To?.Number ?? 0,
            FromLabel = decision.From?.Number.ToString() ?? "?",
            ToLabel = decision.To?.Number.ToString() ?? "?",
            FromName = decision.From is null ? "Unknown monitor" : $"Monitor {decision.From.Number}: {decision.From.Name}",
            ToName = decision.To is null ? "Unknown monitor" : $"Monitor {decision.To.Number}: {decision.To.Name}",
            Time = decision.Timestamp.LocalDateTime.ToString("h:mm:ss tt"),
            // e.g. "Moved from DELL U2417H to ROG PG279Q because you launched it there."
            Detail = decision.Outcome == RoutingOutcome.Failed
                ? $"Couldn't move the window from {fromName} to {toName}. {reason}."
                : $"Moved the window from {fromName} to {toName} because {reason}.",
            Failed = decision.Outcome == RoutingOutcome.Failed,
            IsElevated = decision.Window?.IsElevated ?? false,
        };
    }
}

public sealed partial class OverviewViewModel : ObservableObject
{
    private const int MaxItems = 40;
    private readonly FollowService _service;
    private readonly DateTime _startedAt = DateTime.Now;

    public ObservableCollection<MoveItem> Moves { get; } = [];
    public ObservableCollection<MonitorCard> MonitorCards { get; } = [];

    [ObservableProperty]
    public partial IReadOnlyList<MonitorInfo> Monitors { get; set; } = [];

    [ObservableProperty]
    public partial RoutingDecision? LastMove { get; set; }

    [ObservableProperty]
    public partial int MovedCount { get; set; }

    [ObservableProperty]
    public partial int InPlaceCount { get; set; }

    [ObservableProperty]
    public partial bool IsPaused { get; set; }

    public bool HasMoves => Moves.Count > 0;
    public bool HasSingleMonitor => Monitors.Count < 2;
    public bool ShowAdminWarning => !_service.IsElevated;
    public bool ShowLaunchTrackingWarning => _service.IsElevated && !_service.LaunchTrackingAvailable
                                             && _service.Settings.TargetSource == TargetSource.LaunchPoint;

    public string Summary => MovedCount == 0 && InPlaceCount == 0
        ? $"No windows moved yet. Monitoring since {_startedAt:h:mm tt}."
        : $"{Plural(MovedCount, "window")} moved and {InPlaceCount} already on the correct monitor since {_startedAt:h:mm tt}.";

    public string MonitorSummary => Monitors.Count switch
    {
        0 => "No displays detected",
        1 => "1 display connected",
        _ => $"{Monitors.Count} displays connected",
    };

    public OverviewViewModel(FollowService service)
    {
        _service = service;
        IsPaused = !service.Settings.Enabled;
        Monitors = service.CurrentMonitors.Count > 0 ? service.CurrentMonitors : service.Monitors.GetMonitors();

        service.Routed += OnRouted;
        service.MonitorsChanged += monitors => Monitors = monitors;
        service.SettingsChanged += () =>
        {
            IsPaused = !service.Settings.Enabled;
            OnPropertyChanged(nameof(ShowLaunchTrackingWarning));
        };
        Moves.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasMoves));
    }

    private void OnRouted(RoutingDecision decision)
    {
        if (decision.Outcome == RoutingOutcome.Skipped)
        {
            if (decision.Reason == SkipReason.AlreadyOnTarget) InPlaceCount++;
            return;
        }

        if (decision.Outcome == RoutingOutcome.Moved)
        {
            MovedCount++;
            LastMove = decision;
        }

        Moves.Insert(0, MoveItem.From(decision));
        while (Moves.Count > MaxItems) Moves.RemoveAt(Moves.Count - 1);
    }

    [RelayCommand]
    private void ClearMoves()
    {
        Moves.Clear();
        LastMove = null;
    }

    partial void OnMonitorsChanged(IReadOnlyList<MonitorInfo> value)
    {
        OnPropertyChanged(nameof(MonitorSummary));
        OnPropertyChanged(nameof(HasSingleMonitor));

        MonitorCards.Clear();
        foreach (var monitor in value) MonitorCards.Add(MonitorCard.From(monitor));
    }

    partial void OnMovedCountChanged(int value) => OnPropertyChanged(nameof(Summary));
    partial void OnInPlaceCountChanged(int value) => OnPropertyChanged(nameof(Summary));

    private static string Plural(int count, string word) => count == 1 ? $"1 {word}" : $"{count} {word}s";
}
