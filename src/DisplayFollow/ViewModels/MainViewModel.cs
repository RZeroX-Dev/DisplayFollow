
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DisplayFollow.Services;

namespace DisplayFollow.ViewModels;

public sealed record NavItem(string Title, string IconKey, ObservableObject Page);

public sealed partial class MainViewModel : ObservableObject
{
    private readonly FollowService _service;

    public IReadOnlyList<NavItem> Pages { get; }

    [ObservableProperty]
    public partial NavItem Selected { get; set; }

    [ObservableProperty]
    public partial bool IsEnabled { get; set; }

    public OverviewViewModel Overview { get; }

    public bool IsElevated => _service.IsElevated;
    public string StatusTitle => IsEnabled ? "Window Monitoring Enabled" : "Window Monitoring Paused";
    public string StatusDetail => IsEnabled
        ? "New windows are moved according to your monitor selection settings and app rules."
        : "New windows are left on the monitor where Windows opens them.";

    public MainViewModel(FollowService service)
    {
        _service = service;
        Overview = new OverviewViewModel(service);

        Pages =
        [
            new("Overview", "IconDisplays", Overview),
            new("App Rules", "IconRules", new RulesViewModel(service)),
            new("Activity Log", "IconActivity", new ActivityViewModel()),
            new("Settings", "IconSettings", new SettingsViewModel(service)),
        ];
        Selected = Pages[0];
        IsEnabled = service.Settings.Enabled;

        service.SettingsChanged += () => IsEnabled = service.Settings.Enabled;
    }

    partial void OnIsEnabledChanged(bool value)
    {
        _service.SetEnabled(value);
        OnPropertyChanged(nameof(StatusTitle));
        OnPropertyChanged(nameof(StatusDetail));
    }

    [RelayCommand]
    private void TogglePause() => IsEnabled = !IsEnabled;

    public void ShowPage(int index) => Selected = Pages[Math.Clamp(index, 0, Pages.Count - 1)];
}