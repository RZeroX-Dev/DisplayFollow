using System.Diagnostics.CodeAnalysis;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DisplayFollow.Logging;
using Serilog.Events;
using System.Collections.ObjectModel;
using System.Diagnostics;

namespace DisplayFollow.ViewModels;

public sealed partial class ActivityViewModel : ObservableObject
{
    private const int MaxVisible = 1000;
    private readonly List<LogEntry> _all = [];

    public ObservableCollection<LogEntry> Entries { get; } = [];

    /// <summary>Show entries at this level and above, like a log viewer's level filter.</summary>
    [ObservableProperty] public partial LogEventLevel MinimumLevel { get; set; } = LogEventLevel.Verbose;
    [ObservableProperty] public partial string Search { get; set; } = "";

    // Chips act like radio buttons: clicking the active one keeps it selected.
    public bool ShowAll { get => MinimumLevel == LogEventLevel.Verbose; set => Pick(LogEventLevel.Verbose, value); }
    public bool ShowDebug { get => MinimumLevel == LogEventLevel.Debug; set => Pick(LogEventLevel.Debug, value); }
    public bool ShowInformation { get => MinimumLevel == LogEventLevel.Information; set => Pick(LogEventLevel.Information, value); }
    public bool ShowWarning { get => MinimumLevel == LogEventLevel.Warning; set => Pick(LogEventLevel.Warning, value); }
    public bool ShowError { get => MinimumLevel >= LogEventLevel.Error; set => Pick(LogEventLevel.Error, value); }

    [SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "Bound from XAML, which needs an instance member.")]
    public string LogFolder => LogSetup.LogDirectory;
    public bool IsEmpty => Entries.Count == 0;
    public string CountText => Entries.Count == 1 ? "1 entry" : $"{Entries.Count} entries";

    public ActivityViewModel()
    {
        _all.AddRange(LogSetup.Memory.Snapshot());
        Rebuild();

        LogSetup.Memory.Emitted += entry => Dispatcher.UIThread.Post(() => Add(entry));
        Entries.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(IsEmpty));
            OnPropertyChanged(nameof(CountText));
        };
    }

    private void Pick(LogEventLevel level, bool isChecked)
    {
        if (isChecked) MinimumLevel = level;
        else Dispatcher.UIThread.Post(RaiseChipStates, DispatcherPriority.Background); // undo the uncheck
    }

    private void RaiseChipStates()
    {
        OnPropertyChanged(nameof(ShowAll));
        OnPropertyChanged(nameof(ShowDebug));
        OnPropertyChanged(nameof(ShowInformation));
        OnPropertyChanged(nameof(ShowWarning));
        OnPropertyChanged(nameof(ShowError));
    }

    private void Add(LogEntry entry)
    {
        _all.Add(entry);
        if (_all.Count > LogSetup.Memory.Capacity) _all.RemoveAt(0);

        if (!Matches(entry)) return;
        Entries.Insert(0, entry);
        while (Entries.Count > MaxVisible) Entries.RemoveAt(Entries.Count - 1);
    }

    private bool Matches(LogEntry entry) =>
        entry.Level >= MinimumLevel
        && (string.IsNullOrWhiteSpace(Search)
            || entry.Message.Contains(Search, StringComparison.OrdinalIgnoreCase)
            || entry.Source.Contains(Search, StringComparison.OrdinalIgnoreCase));

    private void Rebuild()
    {
        Entries.Clear();
        foreach (var entry in Enumerable.Reverse(_all).Where(Matches).Take(MaxVisible))
            Entries.Add(entry);
    }

    partial void OnMinimumLevelChanged(LogEventLevel value)
    {
        RaiseChipStates();
        Rebuild();
    }

    partial void OnSearchChanged(string value) => Rebuild();

    [RelayCommand]
    private void ClearView()
    {
        _all.Clear();
        Entries.Clear();
    }

    [RelayCommand]
    private void OpenLogFolder()
    {
        Directory.CreateDirectory(LogFolder);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{LogFolder}\"") { UseShellExecute = true });
    }
}
