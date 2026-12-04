using PostaPrint.Core.Geometry;

namespace PostaPrint.Core.Calibration;

public enum FeedEdge
{
    /// <summary>Rövid éllel előre.</summary>
    ShortEdge,
    /// <summary>Hosszú éllel előre.</summary>
    LongEdge,
}

/// <summary>
/// A kalibráció kulcsa. A sablon logikai geometriája és a nyomtató mechanikai korrekciója
/// külön tárolódik: ez a kulcs csak a nyomtatási oldalt azonosítja.
/// </summary>
public sealed record CalibrationKey(
    string PrinterName,
    string DriverName,
    string Tray,
    string MediaSizeKey,
    string TemplateId,
    FeedEdge Feed)
{
    public static string SizeKey(SizeMm s) => FormattableString.Invariant($"{s.Width:0.0}x{s.Height:0.0}");

    public string ToStorageKey() =>
        string.Join("|", Norm(PrinterName), Norm(DriverName), Norm(Tray), Norm(MediaSizeKey), Norm(TemplateId), Feed);

    private static string Norm(string s) => (s ?? "").Trim().Replace("|", "/");

    public override string ToString() =>
        $"{PrinterName} / {DriverName} / {Tray} / {MediaSizeKey} / {TemplateId} / {(Feed == FeedEdge.LongEdge ? "hosszú él" : "rövid él")}";
}

/// <summary>Nyomtató-mechanikai korrekció. Minden érték milliméterben / fokban / arányban.</summary>
public sealed record CalibrationProfile
{
    public double OffsetXMm { get; init; }
    public double OffsetYMm { get; init; }
    /// <summary>1,0 = nincs korrekció. Pl. 1,002 = 0,2%-kal nagyobb.</summary>
    public double ScaleX { get; init; } = 1.0;
    public double ScaleY { get; init; } = 1.0;
    /// <summary>Kis szögű elforgatás fokban (pozitív = óramutató járása szerint).</summary>
    public double RotationDeg { get; init; }
    public FeedEdge Feed { get; init; } = FeedEdge.ShortEdge;
    public Rotation PaperRotation { get; init; } = Rotation.R0;
    public DateTime? MeasuredAt { get; init; }
    public string Note { get; init; } = "";

    public static CalibrationProfile None { get; } = new();

    public bool IsNeutral =>
        Math.Abs(OffsetXMm) < 1e-9 && Math.Abs(OffsetYMm) < 1e-9 && Math.Abs(ScaleX - 1) < 1e-9 &&
        Math.Abs(ScaleY - 1) < 1e-9 && Math.Abs(RotationDeg) < 1e-9;

    /// <summary>
    /// Korrekciós transzformáció a fizikai lapon: méretarány és forgatás a lap középpontja körül,
    /// majd eltolás. Ezt a nyomtatási backend alkalmazza a már elrendezett oldalra.
    /// </summary>
    public Affine ToTransform(SizeMm sheet)
    {
        var center = new PointMm(sheet.Width / 2, sheet.Height / 2);
        return Affine.Scaling(ScaleX, ScaleY, center)
            .Then(Affine.Rotation(RotationDeg, center))
            .Then(Affine.Translation(OffsetXMm, OffsetYMm));
    }

    public CalibrationProfile Validate()
    {
        if (ScaleX is < 0.9 or > 1.1 || ScaleY is < 0.9 or > 1.1)
            throw new ArgumentOutOfRangeException(nameof(ScaleX), "A méretarány-korrekció 0,9 és 1,1 között lehet.");
        if (Math.Abs(RotationDeg) > 5)
            throw new ArgumentOutOfRangeException(nameof(RotationDeg), "A forgatási korrekció legfeljebb ±5° lehet.");
        if (Math.Abs(OffsetXMm) > 50 || Math.Abs(OffsetYMm) > 50)
            throw new ArgumentOutOfRangeException(nameof(OffsetXMm), "Az eltolás legfeljebb ±50 mm lehet.");
        return this;
    }
}

/// <summary>
/// A kalibrációs tesztoldalon mért értékekből számolja a korrekciót.
/// A tesztoldal ismert pozíciójú referenciapontokat és ismert hosszú szakaszokat tartalmaz;
/// a felhasználó vonalzóval méri a nyomaton a tényleges értékeket.
/// </summary>
public static class CalibrationCalculator
{
    /// <param name="nominalRefX">A referencia-kereszt névleges X-pozíciója a lap bal élétől (mm).</param>
    /// <param name="measuredRefX">A nyomaton mért X-pozíció.</param>
    /// <param name="nominalLengthX">Az ismert vízszintes szakasz névleges hossza.</param>
    /// <param name="measuredLengthX">A nyomaton mért hossz.</param>
    public static CalibrationProfile FromMeasurements(
        SizeMm sheet,
        double nominalRefX, double measuredRefX,
        double nominalRefY, double measuredRefY,
        double nominalLengthX, double measuredLengthX,
        double nominalLengthY, double measuredLengthY,
        double measuredSkewMmOverLength = 0, double skewBaseLengthMm = 0,
        CalibrationProfile? basis = null)
    {
        basis ??= CalibrationProfile.None;
        if (nominalLengthX <= 0 || nominalLengthY <= 0 || measuredLengthX <= 0 || measuredLengthY <= 0)
            throw new ArgumentException("A szakaszhosszaknak pozitívnak kell lenniük.");

        // A nyomtató által okozott méretarány: mért/névleges. Korrekció: ennek reciproka.
        var scaleX = nominalLengthX / measuredLengthX;
        var scaleY = nominalLengthY / measuredLengthY;

        // A referenciapont a méretarány-korrekció után hova kerülne: a középpont körüli skálázás
        // eltolja, ezt kompenzáljuk, hogy az eltolás csak a maradék hibát javítsa.
        var cx = sheet.Width / 2; var cy = sheet.Height / 2;
        var printerFactorX = measuredLengthX / nominalLengthX;
        var printerFactorY = measuredLengthY / nominalLengthY;
        // A nyomtató modellje: mért = c + (névleges − c)·f + hiba  ⇒  hiba = mért − c − (névleges − c)·f
        var errX = measuredRefX - cx - (nominalRefX - cx) * printerFactorX;
        var errY = measuredRefY - cy - (nominalRefY - cy) * printerFactorY;

        var rot = 0.0;
        if (skewBaseLengthMm > 0)
            rot = -Math.Atan2(measuredSkewMmOverLength, skewBaseLengthMm) * 180 / Math.PI;

        return (basis with
        {
            ScaleX = basis.ScaleX * scaleX,
            ScaleY = basis.ScaleY * scaleY,
            OffsetXMm = basis.OffsetXMm - errX / printerFactorX,
            OffsetYMm = basis.OffsetYMm - errY / printerFactorY,
            RotationDeg = basis.RotationDeg + rot,
            MeasuredAt = DateTime.Now,
        }).Validate();
    }

    /// <summary>
    /// Olvasási (logikai) helyzetben mért korrekció átszámítása a fizikai lapra, ha a dokumentum elforgatva
    /// kerül a lapra. Teljesül: R(C_log(p)) = C_fiz(R(p)), ahol R a logikai→fizikai forgatás.
    /// </summary>
    public static CalibrationProfile LogicalToPhysical(CalibrationProfile logical, Rotation rotation) => rotation switch
    {
        Rotation.R90 => logical with { OffsetXMm = -logical.OffsetYMm, OffsetYMm = logical.OffsetXMm, ScaleX = logical.ScaleY, ScaleY = logical.ScaleX },
        Rotation.R180 => logical with { OffsetXMm = -logical.OffsetXMm, OffsetYMm = -logical.OffsetYMm },
        Rotation.R270 => logical with { OffsetXMm = logical.OffsetYMm, OffsetYMm = -logical.OffsetXMm, ScaleX = logical.ScaleY, ScaleY = logical.ScaleX },
        _ => logical,
    };

    /// <summary>Egyszerű eltolás-korrekció: a mért és névleges pozíció különbsége, 0,1 mm-re kerekítve.</summary>
    public static CalibrationProfile ApplyOffset(CalibrationProfile basis, double nominalX, double measuredX, double nominalY, double measuredY) =>
        (basis with
        {
            OffsetXMm = Units.RoundTenth(basis.OffsetXMm - (measuredX - nominalX)),
            OffsetYMm = Units.RoundTenth(basis.OffsetYMm - (measuredY - nominalY)),
            MeasuredAt = DateTime.Now,
        }).Validate();
}
