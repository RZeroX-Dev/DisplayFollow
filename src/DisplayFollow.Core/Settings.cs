using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DisplayFollow.Core;

/// <summary>How the router decides which monitor the user "opened" an app on.</summary>
public enum TargetSource
{
    /// <summary>
    /// Where the mouse was when the app's process started (taskbar click, Start menu,
    /// desktop icon). Falls back to the mouse position when the window appears.
    /// </summary>
    LaunchPoint,

    /// <summary>Where the mouse is when the window first appears.</summary>
    CursorWhenShown,

    /// <summary>The monitor of the window that was focused just before the new one appeared.</summary>
    LastActiveWindow,
}

public sealed class FollowSettings
{
    public bool Enabled { get; set; } = true;
    public TargetSource TargetSource { get; set; } = TargetSource.LaunchPoint;
    public PlacementMode PlacementMode { get; set; } = PlacementMode.KeepRelativePosition;

    /// <summary>Wait this long after a window appears before moving it, so the app finishes its own positioning.</summary>
    public int MoveDelayMs { get; set; } = 120;

    /// <summary>
    /// For this long after a move, if the app jumps its window back to the old monitor
    /// (common with apps that restore a saved position), move it again once.
    /// </summary>
    public int SettleWindowMs { get; set; } = 1500;

    public bool StartWithWindows { get; set; }
    public bool CloseToTray { get; set; } = true;
    public LogVerbosity LogLevel { get; set; } = LogVerbosity.Information;

    public List<AppRule> Rules { get; set; } = [];

    public FollowSettings Clone() =>
        JsonSerializer.Deserialize<FollowSettings>(JsonSerializer.Serialize(this, SettingsStore.JsonOptions), SettingsStore.JsonOptions)!;
}

public enum LogVerbosity
{
    Debug,
    Information,
    Warning,
    Error,
}

/// <summary>Loads and saves settings as JSON. A corrupt file is backed up and replaced with defaults.</summary>
public sealed class SettingsStore(string filePath, ILogger<SettingsStore>? log = null)
{
    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private readonly ILogger _log = (ILogger?)log ?? NullLogger.Instance;

    public string FilePath { get; } = filePath;

    public static string DefaultDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DisplayFollow");

    public FollowSettings Load()
    {
        if (!File.Exists(FilePath))
        {
            if (_log.IsEnabled(LogLevel.Information))
                _log.LogInformation("No settings file at {Path}; using defaults", FilePath);
            return new FollowSettings();
        }

        try
        {
            var json = File.ReadAllText(FilePath);
            var settings = JsonSerializer.Deserialize<FollowSettings>(json, JsonOptions) ?? new FollowSettings();
            settings.Rules ??= [];
            Sanitize(settings);
            if (_log.IsEnabled(LogLevel.Information))
                _log.LogInformation("Loaded settings from {Path} (rules: {RuleCount})", FilePath, settings.Rules.Count);
            return settings;
        }
        catch (Exception exception) when (exception is JsonException or IOException or UnauthorizedAccessException)
        {
            var backup = FilePath + $".corrupt-{DateTime.Now:yyyyMMdd-HHmmss}";
            _log.LogWarning(exception, "Settings file was unreadable; backing it up to {Backup} and using defaults", backup);
            try { File.Copy(FilePath, backup, overwrite: true); } catch (IOException) { /* best effort */ }
            return new FollowSettings();
        }
    }

    public void Save(FollowSettings settings)
    {
        Sanitize(settings);
        var directory = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

        // Write to a temp file then swap, so a crash mid-write never leaves a half-written file.
        var temp = FilePath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(settings, JsonOptions));
        File.Move(temp, FilePath, overwrite: true);
        if (_log.IsEnabled(LogLevel.Debug))
            _log.LogDebug("Saved settings to {Path}", FilePath);
    }

    internal static void Sanitize(FollowSettings settings)
    {
        settings.MoveDelayMs = Math.Clamp(settings.MoveDelayMs, 0, 5000);
        settings.SettleWindowMs = Math.Clamp(settings.SettleWindowMs, 0, 10000);
        foreach (var rule in settings.Rules)
        {
            rule.ProcessPattern = (rule.ProcessPattern ?? "").Trim();
            rule.TitleContains ??= "";
            rule.MonitorNumber = Math.Clamp(rule.MonitorNumber, 1, 16);
        }
    }
}
