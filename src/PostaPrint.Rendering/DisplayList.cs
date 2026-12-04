using PostaPrint.Core.Geometry;
using PostaPrint.Core.Model;
using PostaPrint.Templates;

namespace PostaPrint.Rendering;

/// <summary>Megjelenítési elem. Minden koordináta milliméterben, a sablonoldal bal felső sarkától.</summary>
public abstract record Primitive
{
    public string ElementId { get; init; } = "";
    /// <summary>Az elem saját transzformációja (pl. elforgatás), a koordináták után alkalmazva.</summary>
    public Affine Transform { get; init; } = Affine.Identity;
    public bool Printable { get; init; } = true;
    public bool IsBackground { get; init; }
    /// <summary>Segédvonal / zóna: soha nem kerül végleges nyomatra.</summary>
    public bool IsGuide { get; init; }
}

public sealed record TextPrimitive : Primitive
{
    public string Text { get; init; } = "";
    /// <summary>A sor bal szélének X-e (igazítás után).</summary>
    public double X { get; init; }
    public double BaselineY { get; init; }
    public double WidthMm { get; init; }
    public FontSpec Font { get; init; } = FontSpec.Default;
    public string Color { get; init; } = "#000000";
}

public sealed record LinePrimitive : Primitive
{
    public PointMm From { get; init; }
    public PointMm To { get; init; }
    public double StrokeMm { get; init; } = 0.25;
    public string Color { get; init; } = "#000000";
    public bool Dashed { get; init; }
}

public sealed record RectPrimitive : Primitive
{
    public RectMm Rect { get; init; }
    public double StrokeMm { get; init; } = 0.25;
    public string StrokeColor { get; init; } = "#000000";
    public string FillColor { get; init; } = "";
    public bool Dashed { get; init; }
}

public sealed record ImagePrimitive : Primitive
{
    public RectMm Rect { get; init; }
    public string Path { get; init; } = "";
    public double Opacity { get; init; } = 1.0;
}

/// <summary>Háttér: a forrás (PDF-oldal vagy kép) teljes mérete és a sablonra vetítő transzformáció.</summary>
public sealed record BackgroundPrimitive : Primitive
{
    public string Path { get; init; } = "";
    public int PageIndex { get; init; }
    public bool IsPdf { get; init; }
    /// <summary>A forrás mérete mm-ben (PDF: az oldal mérete; kép: a megadott valós méret).</summary>
    public SizeMm SourceSize { get; init; }
    /// <summary>Forrás mm → sablon mm.</summary>
    public Affine Placement { get; init; } = Affine.Identity;
    /// <summary>A sablonoldal kivágása (ezen kívül nem rajzolunk).</summary>
    public RectMm Clip { get; init; }
    public double Opacity { get; init; } = 1.0;
    /// <summary>Igaz, ha a Placement tiszta eltolás (gyors útvonal: csak a kivágott terület raszterizálása).</summary>
    public bool IsPureTranslation =>
        Math.Abs(Placement.M11 - 1) < 1e-9 && Math.Abs(Placement.M22 - 1) < 1e-9 &&
        Math.Abs(Placement.M12) < 1e-9 && Math.Abs(Placement.M21) < 1e-9;
}

public sealed record FontSpec(string Family, double SizePt, bool Bold = false, bool Italic = false)
{
    public static readonly FontSpec Default = new("Arial", 10);
    public double SizeMm => Units.PtToMm(SizePt);
}

public sealed record LayoutIssue(Severity Severity, string ElementId, string ElementName, string Message)
{
    public override string ToString() => $"{ElementName}: {Message}";
}

public sealed class RenderedPage
{
    public string Name { get; init; } = "";
    public SizeMm Size { get; init; }
    public bool IsBackSide { get; init; }
    public List<Primitive> Items { get; } = new();
    public List<LayoutIssue> Issues { get; } = new();
    /// <summary>Az egyes elemek tényleges befoglaló téglalapja (szerkesztéshez, találatvizsgálathoz).</summary>
    public Dictionary<string, RectMm> ElementBounds { get; } = new();
}

public sealed class RenderedDocument
{
    public required DocumentTemplate Template { get; init; }
    public List<RenderedPage> Pages { get; } = new();
    public IEnumerable<LayoutIssue> Issues => Pages.SelectMany(p => p.Issues);
}

[Flags]
public enum RenderLayers
{
    None = 0,
    /// <summary>Kitöltött adatok és statikus elemek.</summary>
    Content = 1,
    /// <summary>Nyomtatvány-háttér (hivatalos PDF vagy beolvasott kép).</summary>
    Background = 2,
    /// <summary>Postai zónák, ablak, segédvonalak (csak képernyőn).</summary>
    Guides = 4,
    /// <summary>Nem nyomtatandó elemek is (szerkesztéshez).</summary>
    NonPrintable = 8,
    Print = Content,
    PrintWithBackground = Content | Background,
    Preview = Content | Background | Guides,
}
