using System.Text.Json.Serialization;

namespace PostaPrint.Core.Geometry;

public readonly record struct PointMm(double X, double Y)
{
    public static PointMm operator +(PointMm a, PointMm b) => new(a.X + b.X, a.Y + b.Y);
    public static PointMm operator -(PointMm a, PointMm b) => new(a.X - b.X, a.Y - b.Y);
    public double DistanceTo(PointMm o) => Math.Sqrt((X - o.X) * (X - o.X) + (Y - o.Y) * (Y - o.Y));
    public override string ToString() => $"({X:0.##}; {Y:0.##}) mm";
}

public readonly record struct SizeMm(double Width, double Height)
{
    [JsonIgnore] public SizeMm Swapped => new(Height, Width);
    [JsonIgnore] public bool IsLandscape => Width > Height;
    [JsonIgnore] public double Area => Width * Height;
    public override string ToString() => $"{Width:0.#} × {Height:0.#} mm";

    /// <summary>Két méret egyezik-e (tájolástól függetlenül), adott tűréssel.</summary>
    public bool MatchesIgnoringOrientation(SizeMm other, double tolerance = 0.6) =>
        (Math.Abs(Width - other.Width) <= tolerance && Math.Abs(Height - other.Height) <= tolerance) ||
        (Math.Abs(Width - other.Height) <= tolerance && Math.Abs(Height - other.Width) <= tolerance);
}

public readonly record struct RectMm(double X, double Y, double Width, double Height)
{
    [JsonIgnore] public double Left => X;
    [JsonIgnore] public double Top => Y;
    [JsonIgnore] public double Right => X + Width;
    [JsonIgnore] public double Bottom => Y + Height;
    [JsonIgnore] public PointMm Center => new(X + Width / 2, Y + Height / 2);
    [JsonIgnore] public SizeMm Size => new(Width, Height);

    public bool Contains(PointMm p) => p.X >= X && p.X <= Right && p.Y >= Y && p.Y <= Bottom;
    public bool Contains(RectMm r, double tolerance = 1e-6) =>
        r.X >= X - tolerance && r.Y >= Y - tolerance && r.Right <= Right + tolerance && r.Bottom <= Bottom + tolerance;
    public bool IntersectsWith(RectMm r) => r.X < Right && r.Right > X && r.Y < Bottom && r.Bottom > Y;
    public RectMm Inflate(double d) => new(X - d, Y - d, Width + 2 * d, Height + 2 * d);
    public RectMm Offset(double dx, double dy) => new(X + dx, Y + dy, Width, Height);

    public static RectMm FromPoints(PointMm a, PointMm b) =>
        new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    public static RectMm Union(RectMm a, RectMm b)
    {
        var x = Math.Min(a.X, b.X); var y = Math.Min(a.Y, b.Y);
        return new(x, y, Math.Max(a.Right, b.Right) - x, Math.Max(a.Bottom, b.Bottom) - y);
    }

    public RectMm? Intersect(RectMm r)
    {
        var x = Math.Max(X, r.X); var y = Math.Max(Y, r.Y);
        var right = Math.Min(Right, r.Right); var bottom = Math.Min(Bottom, r.Bottom);
        return right > x && bottom > y ? new RectMm(x, y, right - x, bottom - y) : null;
    }

    public override string ToString() => $"[{X:0.##}; {Y:0.##}; {Width:0.##} × {Height:0.##}] mm";
}

/// <summary>Margók milliméterben (bal, felső, jobb, alsó).</summary>
public readonly record struct MarginsMm(double Left, double Top, double Right, double Bottom)
{
    public static MarginsMm Uniform(double v) => new(v, v, v, v);
    public RectMm Deflate(SizeMm page) => new(Left, Top, page.Width - Left - Right, page.Height - Top - Bottom);
}
