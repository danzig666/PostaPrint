namespace PostaPrint.Core.Geometry;

/// <summary>
/// 2D affin transzformáció (sorvektoros konvenció, mint a WPF Matrix):
/// x' = x*M11 + y*M21 + OffsetX ; y' = x*M12 + y*M22 + OffsetY.
/// Az <see cref="Then"/> először ezt, utána a másikat alkalmazza.
/// </summary>
public readonly record struct Affine(double M11, double M12, double M21, double M22, double OffsetX, double OffsetY)
{
    public static readonly Affine Identity = new(1, 0, 0, 1, 0, 0);

    public static Affine Translation(double dx, double dy) => new(1, 0, 0, 1, dx, dy);
    public static Affine Scaling(double sx, double sy) => new(sx, 0, 0, sy, 0, 0);

    public static Affine Scaling(double sx, double sy, PointMm center) =>
        Translation(-center.X, -center.Y).Then(Scaling(sx, sy)).Then(Translation(center.X, center.Y));

    /// <summary>Forgatás az óramutató járásával megegyezően (y lefelé mutató koordinátarendszerben), fokban.</summary>
    public static Affine Rotation(double degrees)
    {
        var r = degrees * Math.PI / 180.0;
        var c = Math.Cos(r); var s = Math.Sin(r);
        // Pontos értékek a derékszögeknél (lebegőpontos zaj elkerülése).
        if (Math.Abs(degrees % 90) < 1e-12)
        {
            c = Math.Round(c); s = Math.Round(s);
        }
        return new(c, s, -s, c, 0, 0);
    }

    public static Affine Rotation(double degrees, PointMm center) =>
        Translation(-center.X, -center.Y).Then(Rotation(degrees)).Then(Translation(center.X, center.Y));

    /// <summary>Először ez, aztán <paramref name="next"/>.</summary>
    public Affine Then(Affine next) => new(
        M11 * next.M11 + M12 * next.M21,
        M11 * next.M12 + M12 * next.M22,
        M21 * next.M11 + M22 * next.M21,
        M21 * next.M12 + M22 * next.M22,
        OffsetX * next.M11 + OffsetY * next.M21 + next.OffsetX,
        OffsetX * next.M12 + OffsetY * next.M22 + next.OffsetY);

    public PointMm Transform(PointMm p) => new(p.X * M11 + p.Y * M21 + OffsetX, p.X * M12 + p.Y * M22 + OffsetY);

    public PointMm TransformVector(PointMm v) => new(v.X * M11 + v.Y * M21, v.X * M12 + v.Y * M22);

    public double Determinant => M11 * M22 - M12 * M21;

    public bool IsIdentity =>
        Math.Abs(M11 - 1) < 1e-12 && Math.Abs(M22 - 1) < 1e-12 && Math.Abs(M12) < 1e-12 &&
        Math.Abs(M21) < 1e-12 && Math.Abs(OffsetX) < 1e-12 && Math.Abs(OffsetY) < 1e-12;

    public Affine Invert()
    {
        var det = Determinant;
        if (Math.Abs(det) < 1e-15) throw new InvalidOperationException("A transzformáció nem invertálható.");
        var i11 = M22 / det; var i12 = -M12 / det; var i21 = -M21 / det; var i22 = M11 / det;
        return new(i11, i12, i21, i22, -(OffsetX * i11 + OffsetY * i21), -(OffsetX * i12 + OffsetY * i22));
    }

    /// <summary>Téglalap képének befoglaló téglalapja.</summary>
    public RectMm TransformBounds(RectMm r)
    {
        var p = new[]
        {
            Transform(new PointMm(r.X, r.Y)), Transform(new PointMm(r.Right, r.Y)),
            Transform(new PointMm(r.X, r.Bottom)), Transform(new PointMm(r.Right, r.Bottom)),
        };
        var minX = p.Min(q => q.X); var minY = p.Min(q => q.Y);
        return new RectMm(minX, minY, p.Max(q => q.X) - minX, p.Max(q => q.Y) - minY);
    }
}
