namespace DisplayFollow.Core;

/// <summary>A point in physical (per-monitor DPI aware) virtual-screen pixels.</summary>
public readonly record struct PixelPoint(int X, int Y);

/// <summary>
/// An axis-aligned rectangle in physical virtual-screen pixels.
/// Right and Bottom are exclusive, matching the Win32 RECT convention.
/// </summary>
public readonly record struct PixelRect(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;
    public int Height => Bottom - Top;
    public bool IsEmpty => Width <= 0 || Height <= 0;
    public PixelPoint Center => new(Left + Width / 2, Top + Height / 2);

    public static PixelRect FromSize(int left, int top, int width, int height) =>
        new(left, top, left + width, top + height);

    public bool Contains(PixelPoint point) =>
        point.X >= Left && point.X < Right && point.Y >= Top && point.Y < Bottom;

    public PixelRect Intersect(PixelRect other)
    {
        var left = Math.Max(Left, other.Left);
        var top = Math.Max(Top, other.Top);
        var right = Math.Min(Right, other.Right);
        var bottom = Math.Min(Bottom, other.Bottom);
        return right > left && bottom > top ? new PixelRect(left, top, right, bottom) : default;
    }

    public long Area => IsEmpty ? 0 : (long)Width * Height;

    /// <summary>Squared distance from a point to the nearest edge of this rect (0 if inside).</summary>
    public long DistanceSquaredTo(PixelPoint point)
    {
        long distanceX = point.X < Left ? Left - point.X : point.X >= Right ? point.X - (Right - 1) : 0;
        long distanceY = point.Y < Top ? Top - point.Y : point.Y >= Bottom ? point.Y - (Bottom - 1) : 0;
        return distanceX * distanceX + distanceY * distanceY;
    }

    public override string ToString() => $"[{Left},{Top} {Width}x{Height}]";
}
