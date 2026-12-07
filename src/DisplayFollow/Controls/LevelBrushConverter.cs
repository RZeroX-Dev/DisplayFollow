using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Serilog.Events;
using System.Globalization;

namespace DisplayFollow.Controls;

/// <summary>
/// Colour for a log level. The level is always written out as text too, so colour only
/// reinforces it. ConverterParameter "bg" returns a faint tint for the level badge.
/// </summary>
public sealed class LevelBrushConverter : IValueConverter
{
    public static readonly LevelBrushConverter Instance = new();

    private static readonly Color Debug = Color.Parse("#6FD1A8");
    private static readonly Color Information = Color.Parse("#8EA2FF");
    private static readonly Color Warning = Color.Parse("#F0B45A");
    private static readonly Color Error = Color.Parse("#F08A7A");

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var color = value is LogEventLevel level
            ? level switch
            {
                LogEventLevel.Verbose or LogEventLevel.Debug => Debug,
                LogEventLevel.Information => Information,
                LogEventLevel.Warning => Warning,
                _ => Error,
            }
            : Debug;

        return parameter as string == "bg"
            ? new ImmutableSolidColorBrush(color, 0.14)
            : new ImmutableSolidColorBrush(color);
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
