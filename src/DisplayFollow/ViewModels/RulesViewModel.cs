using System.Diagnostics.CodeAnalysis;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DisplayFollow.Core;
using DisplayFollow.Services;
using System.Collections.ObjectModel;
using System.ComponentModel;

namespace DisplayFollow.ViewModels;

/// <summary>One choice in a rule's Placement dropdown.</summary>
public sealed record PlacementChoice(RuleAction Behavior, string Label, string Description)
{
    public static IReadOnlyList<PlacementChoice> All { get; } =
    [
        new(RuleAction.FollowLaunch, "Monitor Where Launched", "Follows your default monitor selection setting."),
        new(RuleAction.AlwaysOnMonitor, "Always Use Selected Monitor", "Always opens this application's windows on the selected monitor."),
        new(RuleAction.Ignore, "Keep Current Position", "Leaves this application's windows where Windows places them."),
    ];
}

/// <summary>One choice in a rule's Monitor dropdown.</summary>
public sealed record MonitorOption(int Number, string Name, bool IsConnected)
{
    public string NumberText => Number.ToString();
    public string Label => IsConnected ? Name : $"Monitor {Number} (not connected)";
    public string Description => IsConnected
        ? $"Monitor {Number}: {Name}"
        : "This monitor isn't connected. The application will follow your default monitor settings until it is reconnected.";
}

public sealed partial class RuleItemViewModel : ObservableObject
{
    /// <summary>Set by the list that owns this rule, so the row's delete button can ask it to remove the row.</summary>
    internal Action<RuleItemViewModel>? RemoveRequested { get; set; }

    [RelayCommand]
    private void Remove() => RemoveRequested?.Invoke(this);

    /// <summary>Properties saved to settings; anything else (option lists, selection helpers) is view state.</summary>
    internal static readonly IReadOnlySet<string> PersistedProperties = new HashSet<string>
    {
        nameof(ProcessPattern), nameof(TitleContains), nameof(Behavior), nameof(MonitorNumber), nameof(IsEnabled),
    };

    [ObservableProperty] public partial string ProcessPattern { get; set; } = "";
    [ObservableProperty] public partial string TitleContains { get; set; } = "";
    [ObservableProperty] public partial RuleAction Behavior { get; set; } = RuleAction.FollowLaunch;
    [ObservableProperty] public partial int MonitorNumber { get; set; } = 1;
    [ObservableProperty] public partial bool IsEnabled { get; set; } = true;

    [ObservableProperty] public partial PlacementChoice? SelectedPlacement { get; set; } = PlacementChoice.All[0];
    [ObservableProperty] public partial IReadOnlyList<MonitorOption> MonitorOptions { get; set; } = [];
    [ObservableProperty] public partial MonitorOption? SelectedMonitor { get; set; }

    [SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Bound from XAML, which needs an instance member.")]
    public IReadOnlyList<PlacementChoice> PlacementChoices => PlacementChoice.All;

    /// <summary>The Monitor dropdown only applies to "Always Use Selected Monitor".</summary>
    public bool IsPinned => Behavior == RuleAction.AlwaysOnMonitor;

    partial void OnSelectedPlacementChanged(PlacementChoice? value)
    {
        // The ComboBox briefly reports null while its items are replaced; ignore that.
        if (value is not null) Behavior = value.Behavior;
    }

    partial void OnBehaviorChanged(RuleAction value)
    {
        OnPropertyChanged(nameof(IsPinned));
        var choice = PlacementChoice.All.FirstOrDefault(candidate => candidate.Behavior == value);
        if (!Equals(SelectedPlacement, choice)) SelectedPlacement = choice;
    }

    partial void OnSelectedMonitorChanged(MonitorOption? value)
    {
        if (value is not null) MonitorNumber = value.Number;
    }

    /// <summary>
    /// Rebuilds the Monitor choices from the connected monitors. If this rule names a monitor
    /// that's currently unplugged, it stays listed (marked) so the rule isn't changed.
    /// </summary>
    public void SetMonitors(IReadOnlyList<MonitorInfo> monitors)
    {
        var number = MonitorNumber;

        var options = monitors.Select(monitor => new MonitorOption(monitor.Number, monitor.Name, true)).ToList();
        if (options.All(option => option.Number != number))
            options.Add(new MonitorOption(number, "", false));

        MonitorOptions = [.. options.OrderBy(option => option.Number)];
        SelectedMonitor = MonitorOptions.First(option => option.Number == number);
    }

    public static RuleItemViewModel From(AppRule rule) => new()
    {
        ProcessPattern = rule.ProcessPattern,
        TitleContains = rule.TitleContains,
        Behavior = rule.Action,
        MonitorNumber = rule.MonitorNumber,
        IsEnabled = rule.IsEnabled,
    };

    public AppRule ToRule() => new()
    {
        ProcessPattern = ProcessPattern.Trim(),
        TitleContains = TitleContains.Trim(),
        Action = Behavior,
        MonitorNumber = MonitorNumber,
        IsEnabled = IsEnabled,
    };
}

public sealed partial class RulesViewModel : ObservableObject
{
    private readonly FollowService _service;
    private readonly DispatcherTimer _saveDebounce;
    private IReadOnlyList<MonitorInfo> _monitors;

    public ObservableCollection<RuleItemViewModel> Rules { get; } = [];

    [ObservableProperty] public partial string? SavedNote { get; set; }

    public bool HasRules => Rules.Count > 0;

    public RulesViewModel(FollowService service)
    {
        _service = service;
        _monitors = service.CurrentMonitors.Count > 0 ? service.CurrentMonitors : service.Monitors.GetMonitors();

        _saveDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _saveDebounce.Tick += (_, _) => { _saveDebounce.Stop(); Save(); };

        foreach (var savedRule in service.Settings.Rules)
            Track(RuleItemViewModel.From(savedRule));

        Rules.CollectionChanged += (_, _) => { OnPropertyChanged(nameof(HasRules)); QueueSave(); };

        service.MonitorsChanged += monitors =>
        {
            _monitors = monitors;
            foreach (var rule in Rules) rule.SetMonitors(monitors);
        };
    }

    private void Track(RuleItemViewModel item)
    {
        item.SetMonitors(_monitors);
        item.RemoveRequested = RemoveRule;
        item.PropertyChanged += OnRuleChanged;
        Rules.Add(item);
    }

    private void OnRuleChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is not null && RuleItemViewModel.PersistedProperties.Contains(args.PropertyName))
            QueueSave();
    }

    [RelayCommand]
    private void AddRule() => Track(new RuleItemViewModel());

    private void RemoveRule(RuleItemViewModel item)
    {
        item.PropertyChanged -= OnRuleChanged;
        item.RemoveRequested = null;
        Rules.Remove(item);
    }

    private void QueueSave()
    {
        _saveDebounce.Stop();
        _saveDebounce.Start();
    }

    private void Save()
    {
        var updated = _service.Settings.Clone();
        updated.Rules = [.. Rules.Select(rule => rule.ToRule())];
        _service.Apply(updated);
        SavedNote = $"Saved at {DateTime.Now:h:mm:ss tt}";
    }
}
