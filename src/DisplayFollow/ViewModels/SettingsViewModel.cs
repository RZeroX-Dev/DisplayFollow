
using System.Diagnostics.CodeAnalysis;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using DisplayFollow.Core;
using DisplayFollow.Services;

namespace DisplayFollow.ViewModels;

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly FollowService _service;
    private readonly DispatcherTimer _saveDebounce;
    private bool _loading;
    private bool _isEnabled;

    [ObservableProperty] public partial TargetSource TargetSource { get; set; }
    [ObservableProperty] public partial PlacementMode PlacementMode { get; set; }
    [ObservableProperty] public partial double MoveDelayMs { get; set; }
    [ObservableProperty] public partial double SettleWindowMs { get; set; }
    [ObservableProperty] public partial bool StartWithWindows { get; set; }
    [ObservableProperty] public partial bool CloseToTray { get; set; }
    [ObservableProperty] public partial LogVerbosity LogLevel { get; set; } = LogVerbosity.Information;

    public bool IsEnabled
    {
        get => _isEnabled;
        set => SetProperty(ref _isEnabled, value);
    }

    public bool IsElevated => _service.IsElevated;
    public bool IsNotElevated => !_service.IsElevated;
    [SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Bound from XAML, which needs an instance member.")]
    public string SettingsPath => Path.Combine(SettingsStore.DefaultDirectory, "settings.json");

    // Radio button adapters (one bool per enum value keeps the XAML free of converters).
    public bool UseLaunchPoint { get => TargetSource == TargetSource.LaunchPoint; set { if (value) TargetSource = TargetSource.LaunchPoint; } }
    public bool UseCursor { get => TargetSource == TargetSource.CursorWhenShown; set { if (value) TargetSource = TargetSource.CursorWhenShown; } }
    public bool UseLastActive { get => TargetSource == TargetSource.LastActiveWindow; set { if (value) TargetSource = TargetSource.LastActiveWindow; } }
    public bool KeepRelative { get => PlacementMode == PlacementMode.KeepRelativePosition; set { if (value) PlacementMode = PlacementMode.KeepRelativePosition; } }
    public bool CenterWindows { get => PlacementMode == PlacementMode.Center; set { if (value) PlacementMode = PlacementMode.Center; } }
    public bool LogDebug { get => LogLevel == LogVerbosity.Debug; set { if (value) LogLevel = LogVerbosity.Debug; } }
    public bool LogInformation { get => LogLevel == LogVerbosity.Information; set { if (value) LogLevel = LogVerbosity.Information; } }
    public bool LogWarning { get => LogLevel == LogVerbosity.Warning; set { if (value) LogLevel = LogVerbosity.Warning; } }
    public bool LogError { get => LogLevel == LogVerbosity.Error; set { if (value) LogLevel = LogVerbosity.Error; } }

    public string MoveDelayText => $"{MoveDelayMs:0} ms";
    public string SettleText => SettleWindowMs < 1 ? "Off" : $"{SettleWindowMs / 1000:0.0} s";

    public SettingsViewModel(FollowService service)
    {
        _service = service;
        _saveDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _saveDebounce.Tick += (_, _) => { _saveDebounce.Stop(); Save(); };
        Load(service.Settings);
        service.SettingsChanged += () => { if (!_saveDebounce.IsEnabled) Load(service.Settings); };
    }

    private void Load(FollowSettings settings)
    {
        _loading = true;
        TargetSource = settings.TargetSource;
        PlacementMode = settings.PlacementMode;
        MoveDelayMs = settings.MoveDelayMs;
        SettleWindowMs = settings.SettleWindowMs;
        IsEnabled = settings.Enabled;
        StartWithWindows = settings.StartWithWindows;
        CloseToTray = settings.CloseToTray;
        LogLevel = settings.LogLevel;
        _loading = false;
    }

    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs args)
    {
        base.OnPropertyChanged(args);

        switch (args.PropertyName)
        {
            case nameof(TargetSource):
                base.OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs(nameof(UseLaunchPoint)));
                base.OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs(nameof(UseCursor)));
                base.OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs(nameof(UseLastActive)));
                break;
            case nameof(PlacementMode):
                base.OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs(nameof(KeepRelative)));
                base.OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs(nameof(CenterWindows)));
                break;
            case nameof(MoveDelayMs):
                base.OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs(nameof(MoveDelayText)));
                break;
            case nameof(SettleWindowMs):
                base.OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs(nameof(SettleText)));
                break;
            case nameof(LogLevel):
                base.OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs(nameof(LogDebug)));
                base.OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs(nameof(LogInformation)));
                base.OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs(nameof(LogWarning)));
                base.OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs(nameof(LogError)));
                break;
        }

        if (!_loading && args.PropertyName is nameof(TargetSource) or nameof(PlacementMode) or nameof(MoveDelayMs)
                or nameof(SettleWindowMs) or nameof(IsEnabled) or nameof(StartWithWindows) or nameof(CloseToTray) or nameof(LogLevel))
        {
            _saveDebounce.Stop();
            _saveDebounce.Start();
        }
    }

    private void Save()
    {
        var settings = _service.Settings.Clone();
        settings.TargetSource = TargetSource;
        settings.PlacementMode = PlacementMode;
        settings.MoveDelayMs = (int)Math.Round(MoveDelayMs);
        settings.SettleWindowMs = (int)Math.Round(SettleWindowMs);
        settings.Enabled = IsEnabled;
        settings.StartWithWindows = StartWithWindows;
        settings.CloseToTray = CloseToTray;
        settings.LogLevel = LogLevel;
        _service.Apply(settings);
    }
}
