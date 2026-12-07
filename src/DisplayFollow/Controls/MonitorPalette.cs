using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using System.Globalization;

namespace DisplayFollow.Controls;

/// <summary>Each monitor's signal colour. Kept in sync with Signal1..4 in Tokens.axaml.</summary>
public static class MonitorPalette
{
    private static readonly Color[] Colors =
    [
        Color.Parse("#F0B45A"),
        Color.Parse("#8EA2FF"),
        Color.Parse("#6FD1A8"),
        Color.Parse("#E58FC8"),
    ];

    private static readonly IBrush[] Brushes = [.. Colors.Select(color => (IBrush)new ImmutableSolidColorBrush(color))];

    public static readonly IBrush Neutral = new ImmutableSolidColorBrush(Color.Parse("#E7EAF0"));

    public static Color ColorFor(int monitorNumber) =>
        monitorNumber <= 0 ? Color.Parse("#E7EAF0") : Colors[(monitorNumber - 1) % Colors.Length];

    public static IBrush BrushFor(int monitorNumber) =>
        monitorNumber <= 0 ? Neutral : Brushes[(monitorNumber - 1) % Brushes.Length];
}

/// <summary>Binds a 1-based monitor number to its signal brush.</summary>
public sealed class MonitorBrushConverter : IValueConverter
{
    public static readonly MonitorBrushConverter Instance = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is int monitorNumber ? MonitorPalette.BrushFor(monitorNumber) : MonitorPalette.Neutral;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
