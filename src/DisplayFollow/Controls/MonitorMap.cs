using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using DisplayFollow.Core;
using System.Globalization;
using PixelRect = DisplayFollow.Core.PixelRect;

namespace DisplayFollow.Controls;

/// <summary>
/// A to-scale drawing of the user's display layout. When a window is moved, its old spot
/// is drawn as a dashed ghost and its new spot fills in on the target monitor, joined by
/// an arc — so the map doubles as a live answer to "where did that window go?".
/// </summary>
public sealed class MonitorMap : Control
{
    public static readonly StyledProperty<IReadOnlyList<MonitorInfo>?> MonitorsProperty =
        AvaloniaProperty.Register<MonitorMap, IReadOnlyList<MonitorInfo>?>(nameof(Monitors));

    public static readonly StyledProperty<RoutingDecision?> LastMoveProperty =
        AvaloniaProperty.Register<MonitorMap, RoutingDecision?>(nameof(LastMove));

    public static readonly StyledProperty<bool> IsPausedProperty =
        AvaloniaProperty.Register<MonitorMap, bool>(nameof(IsPaused));

    public IReadOnlyList<MonitorInfo>? Monitors
    {
        get => GetValue(MonitorsProperty);
        set => SetValue(MonitorsProperty, value);
    }

    public RoutingDecision? LastMove
    {
        get => GetValue(LastMoveProperty);
        set => SetValue(LastMoveProperty, value);
    }

    public bool IsPaused
    {
        get => GetValue(IsPausedProperty);
        set => SetValue(IsPausedProperty, value);
    }

    private static readonly TimeSpan AnimationLength = TimeSpan.FromMilliseconds(520);
    private DateTime _moveStartedUtc = DateTime.MinValue;

    private static readonly Typeface NumberFace = new("Segoe UI Variable Display, Segoe UI", FontStyle.Normal, FontWeight.SemiBold);
    private static readonly Typeface LabelFace = new("Segoe UI Variable Text, Segoe UI");
    private static readonly Typeface NameFace = new("Segoe UI Variable Text, Segoe UI", FontStyle.Normal, FontWeight.SemiBold);

    private static readonly IBrush ScreenFill = new ImmutableSolidColorBrush(Color.Parse("#1D2331"));
    private static readonly IBrush TaskbarFill = new ImmutableSolidColorBrush(Color.Parse("#262D3D"));
    private static readonly IBrush Muted = new ImmutableSolidColorBrush(Color.Parse("#E7EAF0"));
    private static readonly IBrush Strong = new ImmutableSolidColorBrush(Color.Parse("#E7EAF0"));

    static MonitorMap()
    {
        AffectsRender<MonitorMap>(MonitorsProperty, LastMoveProperty, IsPausedProperty);
        LastMoveProperty.Changed.AddClassHandler<MonitorMap>((map, _) => map.StartAnimation());
    }

    private void StartAnimation()
    {
        _moveStartedUtc = DateTime.UtcNow;
        RequestFrame();
    }

    private void RequestFrame() =>
        TopLevel.GetTopLevel(this)?.RequestAnimationFrame(_ => InvalidateVisual());

    public override void Render(DrawingContext context)
    {
        var monitors = Monitors;
        if (monitors is null || monitors.Count == 0)
        {
            DrawCentered(context, "No displays detected", Muted, 14);
            return;
        }

        // Fit the whole virtual desktop into the control with breathing room.
        var minX = monitors.Min(monitor => monitor.Bounds.Left);
        var minY = monitors.Min(monitor => monitor.Bounds.Top);
        var maxX = monitors.Max(monitor => monitor.Bounds.Right);
        var maxY = monitors.Max(monitor => monitor.Bounds.Bottom);
        const double padding = 28;
        var available = new Size(Math.Max(1, Bounds.Width - padding * 2), Math.Max(1, Bounds.Height - padding * 2));
        var scale = Math.Min(available.Width / Math.Max(1, maxX - minX), available.Height / Math.Max(1, maxY - minY));
        var offset = new Point(
            padding + (available.Width - (maxX - minX) * scale) / 2,
            padding + (available.Height - (maxY - minY) * scale) / 2);

        Rect Map(PixelRect desktopRect) => new(
            offset.X + (desktopRect.Left - minX) * scale,
            offset.Y + (desktopRect.Top - minY) * scale,
            desktopRect.Width * scale,
            desktopRect.Height * scale);

        var opacity = IsPaused ? 0.45 : 1.0;
        using (context.PushOpacity(opacity))
        {
            // Each tile keeps its number and name in a header; windows are drawn only in the
            // area below it, so a moved window never covers the monitor's label.
            var bodies = new Dictionary<string, (MonitorInfo Monitor, Rect Body)>(StringComparer.OrdinalIgnoreCase);
            foreach (var monitor in monitors)
                bodies[monitor.DeviceName] = (monitor, DrawMonitor(context, monitor, Map(monitor.Bounds).Deflate(4), Map(monitor.WorkArea).Deflate(4)));

            DrawLastMove(context, bodies);
        }

        if (IsPaused)
            DrawCentered(context, "Disabled", Strong, 15);
    }

    /// <summary>Draws one monitor tile and returns the area below its header where windows are drawn.</summary>
    private static Rect DrawMonitor(DrawingContext context, MonitorInfo monitor, Rect tile, Rect work)
    {
        var signal = MonitorPalette.ColorFor(monitor.Number);
        var pen = new Pen(new SolidColorBrush(signal, 0.85), 1.5);

        context.DrawRectangle(ScreenFill, pen, tile, 10, 10);

        // Taskbar band: whatever the work area doesn't cover along the bottom (or other edges).
        var clip = new RoundedRect(tile, 10);
        using (context.PushClip(clip))
        {
            if (work.Bottom < tile.Bottom - 1)
                context.DrawRectangle(TaskbarFill, null, new Rect(tile.Left, work.Bottom, tile.Width, tile.Bottom - work.Bottom));
            if (work.Top > tile.Top + 1)
                context.DrawRectangle(TaskbarFill, null, new Rect(tile.Left, tile.Top, tile.Width, work.Top - tile.Top));
        }

        // Large number, the thing people actually say out loud: "put it on 2".
        var numberSize = Math.Clamp(tile.Height * 0.26, 18, 40);
        var number = Text(monitor.Number.ToString(CultureInfo.InvariantCulture), NumberFace, numberSize, new SolidColorBrush(signal));
        var top = Math.Max(tile.Top, work.Top) + 8;
        context.DrawText(number, new Point(tile.Left + 14, top));

        // Model name with resolution and scaling under it, beside the number, trimmed to fit.
        var textLeft = tile.Left + 14 + number.Width + 10;
        var textWidth = tile.Right - 12 - textLeft;
        var headerBottom = top + number.Height;
        if (textWidth > 40)
        {
            var name = Text(monitor.Name, NameFace, 13, Strong);
            name.MaxTextWidth = textWidth;
            name.MaxLineCount = 1;
            name.Trimming = TextTrimming.CharacterEllipsis;

            FormattedText? detail = null;
            if (tile.Height > 90)
            {
                detail = Text($"{monitor.Bounds.Width} × {monitor.Bounds.Height} at {monitor.Scale * 100:0}%" + (monitor.IsPrimary ? ", primary" : ""),
                    LabelFace, 11.5, Muted);
                detail.MaxTextWidth = textWidth;
                detail.MaxLineCount = 1;
                detail.Trimming = TextTrimming.CharacterEllipsis;
            }

            var blockHeight = name.Height + (detail is null ? 0 : detail.Height + 1);
            var textTop = top + Math.Max(0, (number.Height - blockHeight) / 2);
            context.DrawText(name, new Point(textLeft, textTop));
            if (detail is not null) context.DrawText(detail, new Point(textLeft, textTop + name.Height + 1));
            headerBottom = Math.Max(headerBottom, textTop + blockHeight);
        }

        var bodyTop = headerBottom + 6;
        var bodyBottom = Math.Min(work.Bottom, tile.Bottom) - 8;
        if (bodyBottom - bodyTop < 16) bodyTop = Math.Max(tile.Top + 6, bodyBottom - 16);
        return new Rect(tile.Left + 10, bodyTop, Math.Max(1, tile.Width - 20), Math.Max(1, bodyBottom - bodyTop));
    }

    /// <summary>Maps a window rectangle (desktop pixels) into a monitor tile's window area, keeping its relative position and size.</summary>
    private static Rect MapInto(Rect body, MonitorInfo monitor, PixelRect window)
    {
        var area = monitor.WorkArea.Width > 0 && monitor.WorkArea.Height > 0 ? monitor.WorkArea : monitor.Bounds;
        var scaleX = body.Width / Math.Max(1, area.Width);
        var scaleY = body.Height / Math.Max(1, area.Height);
        var width = SafeClamp(window.Width * scaleX, 8, body.Width);
        var height = SafeClamp(window.Height * scaleY, 8, body.Height);
        var left = SafeClamp(body.Left + (window.Left - area.Left) * scaleX, body.Left, body.Right - width);
        var top = SafeClamp(body.Top + (window.Top - area.Top) * scaleY, body.Top, body.Bottom - height);
        return new Rect(left, top, width, height);
    }

    /// <summary>Like Math.Clamp, but never throws when a tiny tile makes max smaller than min.</summary>
    private static double SafeClamp(double value, double min, double max) => max < min ? min : Math.Clamp(value, min, max);

    private void DrawLastMove(DrawingContext context, Dictionary<string, (MonitorInfo Monitor, Rect Body)> bodies)
    {
        var move = LastMove;
        if (move is not { Outcome: RoutingOutcome.Moved, Window: not null, NewBounds: not null, From: not null, To: not null }) return;

        // Monitors may have been rearranged since the move; skip if either one no longer exists.
        if (!bodies.TryGetValue(move.From.DeviceName, out var sourceTile) || !bodies.TryGetValue(move.To.DeviceName, out var targetTile)) return;

        var elapsed = DateTime.UtcNow - _moveStartedUtc;
        var progress = Math.Clamp(elapsed.TotalMilliseconds / AnimationLength.TotalMilliseconds, 0, 1);
        var eased = 1 - Math.Pow(1 - progress, 3);

        var ghost = MapInto(sourceTile.Body, sourceTile.Monitor, move.Window.Bounds);
        var landed = MapInto(targetTile.Body, targetTile.Monitor, move.NewBounds.Value);
        var signal = MonitorPalette.ColorFor(move.To.Number);

        // Ghost where it would have opened.
        var ghostPen = new Pen(Muted, 1.2, new DashStyle([3, 3], 0));
        context.DrawRectangle(null, ghostPen, ghost, 6, 6);

        // Arc between the two, drawn progressively. The bend is kept low enough that it
        // stays below the monitors' headers instead of crossing their names.
        var arcStart = ghost.Center;
        var arcEnd = landed.Center;
        var ceiling = Math.Max(sourceTile.Body.Top, targetTile.Body.Top);
        var lift = Math.Min(60, Math.Abs(arcEnd.X - arcStart.X) * 0.2 + 16);
        var control = new Point((arcStart.X + arcEnd.X) / 2, Math.Min(arcStart.Y, arcEnd.Y) - lift);
        // A quadratic curve peaks halfway between the chord and the control point.
        var peak = ((arcStart.Y + arcEnd.Y) / 2 + control.Y) / 2;
        if (peak < ceiling) control = new Point(control.X, control.Y + (ceiling - peak) * 2);
        var arcTip = Bezier(arcStart, control, arcEnd, eased);
        var arcGeometry = new StreamGeometry();
        using (var figure = arcGeometry.Open())
        {
            figure.BeginFigure(arcStart, false);
            const int steps = 24;
            for (var segment = 1; segment <= steps; segment++)
                figure.LineTo(Bezier(arcStart, control, arcEnd, eased * segment / steps));
            figure.EndFigure(false);
        }
        context.DrawGeometry(null, new Pen(new SolidColorBrush(signal, 0.9), 2, lineCap: PenLineCap.Round), arcGeometry);
        context.DrawEllipse(new SolidColorBrush(signal), null, arcTip, 3.5, 3.5);

        // The window in its new home, fading in.
        var fill = new SolidColorBrush(signal, 0.28 * eased);
        var outline = new Pen(new SolidColorBrush(signal, eased), 1.5);
        context.DrawRectangle(fill, outline, landed, 6, 6);

        if (landed.Width > 50 && landed.Height > 24 && eased > 0.6)
        {
            var label = Text(move.Window.DisplayName, LabelFace, 11.5, Strong);
            label.MaxTextWidth = Math.Max(1, landed.Width - 14);
            label.MaxLineCount = 1;
            label.Trimming = TextTrimming.CharacterEllipsis;
            context.DrawText(label, new Point(landed.Left + 7, landed.Top + 5));
        }

        if (progress < 1) RequestFrame();
    }

    private static Point Bezier(Point start, Point control, Point end, double progress)
    {
        var remaining = 1 - progress;
        return new Point(
            remaining * remaining * start.X + 2 * remaining * progress * control.X + progress * progress * end.X,
            remaining * remaining * start.Y + 2 * remaining * progress * control.Y + progress * progress * end.Y);
    }

    private void DrawCentered(DrawingContext context, string text, IBrush brush, double size)
    {
        var formatted = Text(text, LabelFace, size, brush);
        context.DrawText(formatted, new Point((Bounds.Width - formatted.Width) / 2, (Bounds.Height - formatted.Height) / 2));
    }

    private static FormattedText Text(string text, Typeface face, double size, IBrush brush) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, face, size, brush);

}
