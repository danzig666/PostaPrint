namespace PostaPrint.Core.Geometry;

public enum Rotation
{
    R0 = 0,
    R90 = 90,
    R180 = 180,
    R270 = 270,
}

/// <summary>
/// Logikai oldal (pl. fekvő boríték) leképezése a fizikai lapra, amely a nyomtatóba kerül.
/// 90°-nál a logikai oldal az óramutató járásával megegyezően fordul.
/// </summary>
public static class PageRotation
{
    public static Rotation Normalize(int degrees)
    {
        var d = ((degrees % 360) + 360) % 360;
        return d switch
        {
            0 => Rotation.R0,
            90 => Rotation.R90,
            180 => Rotation.R180,
            270 => Rotation.R270,
            _ => throw new ArgumentOutOfRangeException(nameof(degrees), "Csak 0, 90, 180 és 270 fok támogatott."),
        };
    }

    public static SizeMm RotatedSize(SizeMm logical, Rotation rotation) =>
        rotation is Rotation.R90 or Rotation.R270 ? logical.Swapped : logical;

    /// <summary>Transzformáció logikai koordinátákból a fizikai lap koordinátáiba.</summary>
    public static Affine LogicalToPhysical(SizeMm logical, Rotation rotation) => rotation switch
    {
        Rotation.R0 => Affine.Identity,
        // (x,y) → (H − y, x)
        Rotation.R90 => Affine.Rotation(90).Then(Affine.Translation(logical.Height, 0)),
        // (x,y) → (W − x, H − y)
        Rotation.R180 => Affine.Rotation(180).Then(Affine.Translation(logical.Width, logical.Height)),
        // (x,y) → (y, W − x)
        Rotation.R270 => Affine.Rotation(270).Then(Affine.Translation(0, logical.Width)),
        _ => Affine.Identity,
    };

    public static string DisplayName(Rotation r) => $"{(int)r}°";
}
