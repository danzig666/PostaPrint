namespace PostaPrint.Core.Geometry;

/// <summary>
/// Mértékegység-átváltások. A dokumentumok logikai koordináta-rendszere mindig milliméter.
/// 1 inch = 25,4 mm = 72 PDF-pont = 96 WPF DIP.
/// </summary>
public static class Units
{
    public const double MmPerInch = 25.4;
    public const double PointsPerInch = 72.0;
    public const double DipsPerInch = 96.0;

    public static double MmToPt(double mm) => mm / MmPerInch * PointsPerInch;
    public static double PtToMm(double pt) => pt / PointsPerInch * MmPerInch;
    public static double MmToDip(double mm) => mm / MmPerInch * DipsPerInch;
    public static double DipToMm(double dip) => dip / DipsPerInch * MmPerInch;
    public static double MmToInch(double mm) => mm / MmPerInch;
    public static double InchToMm(double inch) => inch * MmPerInch;
    public static double PtToDip(double pt) => pt / PointsPerInch * DipsPerInch;
    public static double DipToPt(double dip) => dip / DipsPerInch * PointsPerInch;

    /// <summary>Milliméter → képpont adott DPI mellett.</summary>
    public static double MmToPixels(double mm, double dpi) => mm / MmPerInch * dpi;

    /// <summary>Betűméret pontban → milliméter (em-magasság).</summary>
    public static double FontPtToMm(double pt) => PtToMm(pt);

    /// <summary>0,1 mm-re kerekítés (a felületen megjelenített pontosság).</summary>
    public static double RoundTenth(double mm) => Math.Round(mm, 1, MidpointRounding.AwayFromZero);
}
