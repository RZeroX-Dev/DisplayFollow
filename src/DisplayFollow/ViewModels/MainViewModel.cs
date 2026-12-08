
using CommunityToolkit.Mvvm.ComponentModel;
using DisplayFollow.Services;

namespace DisplayFollow.ViewModels;

public sealed record NavItem(string Title, string IconKey, ObservableObject Page);

public sealed partial class MainViewModel : ObservableObject
{
    private readonly FollowService _service;

    /// <summary>Every page, in order. <see cref="ShowPage"/> counts into this list.</summary>
    public IReadOnlyList<NavItem> Pages { get; }

    /// <summary>The pages grouped at the top of the sidebar.</summary>
    public IReadOnlyList<NavItem> MainPages { get; }

    /// <summary>The pages below the divider at the bottom of the sidebar.</summary>
    public IReadOnlyList<NavItem> FooterPages { get; }

    [ObservableProperty]
    public partial NavItem Selected { get; set; }

    // The sidebar is two lists, and each one shows the selection only when it holds the selected page. Choosing a
    // page in one list clears the other because its selection reads null; that null is ignored here rather than
    // written back, so it can't deselect the page.
    public NavItem? SelectedMain
    {
        get => MainPages.Contains(Selected) ? Selected : null;
        set { if (value is not null) Selected = value; }
    }

    public NavItem? SelectedFooter
    {
        get => FooterPages.Contains(Selected) ? Selected : null;
        set { if (value is not null) Selected = value; }
    }

    [ObservableProperty]
    public partial bool IsEnabled { get; set; }

    public OverviewViewModel Overview { get; }

    public MainViewModel(FollowService service)
    {
        _service = service;
        Overview = new OverviewViewModel(service);

        MainPages =
        [
            new("Overview", "IconDisplays", Overview),
            new("App Rules", "IconRules", new RulesViewModel(service)),
            new("Activity Log", "IconActivity", new ActivityViewModel()),
        ];
        FooterPages = [new("Settings", "IconSettings", new SettingsViewModel(service))];
        Pages = [.. MainPages, .. FooterPages];
        Selected = Pages[0];
        IsEnabled = service.Settings.Enabled;

        service.SettingsChanged += () => IsEnabled = service.Settings.Enabled;
    }

    partial void OnSelectedChanged(NavItem value)
    {
        OnPropertyChanged(nameof(SelectedMain));
        OnPropertyChanged(nameof(SelectedFooter));
    }

    partial void OnIsEnabledChanged(bool value) => _service.SetEnabled(value);

    public void ShowPage(int index) => Selected = Pages[Math.Clamp(index, 0, Pages.Count - 1)];
}