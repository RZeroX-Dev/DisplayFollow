using DisplayFollow.Core;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Parsing;
using System.Text;

namespace DisplayFollow.Logging;

/// <summary>One line in the in-app activity log.</summary>
public sealed record LogEntry(DateTimeOffset Timestamp, LogEventLevel Level, string Source, string Message, string? Exception)
{
    public string Time => Timestamp.LocalDateTime.ToString("HH:mm:ss");
    public string LevelText => Level switch
    {
        LogEventLevel.Verbose => "Trace",
        LogEventLevel.Debug => "Debug",
        LogEventLevel.Information => "Information",
        LogEventLevel.Warning => "Warning",
        LogEventLevel.Error => "Error",
        _ => "Fatal",
    };
}

/// <summary>Keeps the most recent log events in memory so the UI can show them live.</summary>
public sealed class InMemorySink(int capacity = 2000) : ILogEventSink
{
    private readonly Lock _gate = new();
    private readonly LinkedList<LogEntry> _buffer = new();

    public int Capacity { get; } = capacity;
    public event Action<LogEntry>? Emitted;

    public void Emit(LogEvent logEvent)
    {
        var source = logEvent.Properties.TryGetValue("SourceContext", out var sourceContext)
            ? sourceContext.ToString().Trim('"').Split('.').Last()
            : "App";

        var entry = new LogEntry(logEvent.Timestamp, logEvent.Level, source, RenderPlain(logEvent), logEvent.Exception?.ToString());

        lock (_gate)
        {
            _buffer.AddLast(entry);
            while (_buffer.Count > Capacity) _buffer.RemoveFirst();
        }

        Emitted?.Invoke(entry);
    }

    /// <summary>
    /// Renders the message the way the log file does. Serilog's own RenderMessage wraps every string
    /// argument in quotes (and escapes quotes inside it), which looks wrong in the activity list.
    /// </summary>
    private static string RenderPlain(LogEvent logEvent)
    {
        var text = new StringBuilder();
        foreach (var token in logEvent.MessageTemplate.Tokens)
        {
            if (token is PropertyToken property && logEvent.Properties.TryGetValue(property.PropertyName, out var value))
                text.Append(value is ScalarValue { Value: string plain } ? plain : value.ToString(property.Format, null));
            else
                text.Append(token);
        }
        return text.ToString();
    }

    public IReadOnlyList<LogEntry> Snapshot()
    {
        lock (_gate) return [.. _buffer];
    }
}

/// <summary>
/// Adds "Namespace.Class: " for events logged from a class, and nothing for app-level events,
/// so lines without a source don't start with a stray ": ".
/// </summary>
internal sealed class SourcePrefixEnricher : ILogEventEnricher
{
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory factory)
    {
        var source = logEvent.Properties.TryGetValue("SourceContext", out var value) && value is ScalarValue { Value: string contextName }
            ? contextName
            : null;
        logEvent.AddPropertyIfAbsent(factory.CreateProperty("SourcePrefix", string.IsNullOrEmpty(source) ? "" : source + ": "));
    }
}

public static class LogSetup
{
    public static string LogDirectory => Path.Combine(SettingsStore.DefaultDirectory, "logs");

    public static LoggingLevelSwitch LevelSwitch { get; } = new(LogEventLevel.Information);

    public static InMemorySink Memory { get; } = new();

    public static void Configure()
    {
        Directory.CreateDirectory(LogDirectory);

        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.ControlledBy(LevelSwitch)
            .Enrich.FromLogContext()
            .Enrich.With<SourcePrefixEnricher>()
            .WriteTo.File(
                Path.Combine(LogDirectory, "displayfollow-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 14,
                fileSizeLimitBytes: 10 * 1024 * 1024,
                rollOnFileSizeLimit: true,
                shared: true,
                outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] {SourcePrefix:l}{Message:lj}{NewLine}{Exception}")
            .WriteTo.Sink(Memory)
            .CreateLogger();
    }

    public static void Apply(LogVerbosity verbosity) =>
        LevelSwitch.MinimumLevel = verbosity switch
        {
            LogVerbosity.Debug => LogEventLevel.Debug,
            LogVerbosity.Warning => LogEventLevel.Warning,
            LogVerbosity.Error => LogEventLevel.Error,
            _ => LogEventLevel.Information,
        };
}
