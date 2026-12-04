using System.Text.Json.Serialization;
using PostaPrint.Core.Geometry;
using PostaPrint.Core.Model;

namespace PostaPrint.Templates;

public enum ElementType
{
    StaticText,
    FieldText,
    MultilineText,
    CheckBox,
    Mark,
    Line,
    Rectangle,
    Image,
    Logo,
    TrackingId,
    Barcode,
}

public enum TextAlign { Left, Center, Right }

public enum VerticalAlign { Top, Center, Bottom }

public enum MarkStyle { Cross, Check }

public enum ZoneKind
{
    Sender,
    Recipient,
    Franking,
    CodeBand,
    SideBand,
    PostalMarkings,
    Window,
    QuietZone,
    Other,
}

public sealed class TemplateElement
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "";
    public ElementType Type { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; } = 40;
    public double Height { get; set; } = 6;
    /// <summary>Elforgatás fokban, az elem bal felső sarka körül.</summary>
    public double Rotation { get; set; }
    /// <summary>Statikus szöveg, vagy összetett mezőkifejezés: „{sender.name} – {project}”.</summary>
    public string Text { get; set; } = "";
    /// <summary>Adatmező kulcsa (FieldText, MultilineText, CheckBox, TrackingId).</summary>
    public string Binding { get; set; } = "";
    public string FontFamily { get; set; } = "Arial";
    public double FontSize { get; set; } = 10;
    public bool Bold { get; set; }
    public bool Italic { get; set; }
    public string Color { get; set; } = "#000000";
    public TextAlign Align { get; set; } = TextAlign.Left;
    /// <summary>Függőleges igazítás a dobozon belül (címblokknál alul: az irányítószám helye állandó).</summary>
    public VerticalAlign VAlign { get; set; } = VerticalAlign.Top;
    /// <summary>Sortávolság a betűméret szorzójaként (1,0 = szimpla, legfeljebb 1,5 a címzési előírás szerint).</summary>
    public double LineSpacing { get; set; } = 1.15;
    /// <summary>0 = korlátlan.</summary>
    public int MaxLines { get; set; }
    public bool Wrap { get; set; } = true;
    /// <summary>Ha a szöveg nem fér el, a betűméret csökkenhet eddig (0 = nincs zsugorítás).</summary>
    public double MinFontSize { get; set; }
    /// <summary>Az első sor alapvonala a doboz tetejétől (0 = automatikus: ascent).</summary>
    public double BaselineOffset { get; set; }
    /// <summary>Az utolsó sor alapvonalát a doboz aljához igazítja (űrlapmezők pontozott vonalához).</summary>
    public bool BaselineAtBottom { get; set; }
    public double BottomBaselineInset { get; set; } = 0.9;
    /// <summary>Feltétel, pl. „service.returnReceipt”, „!recipient.domestic”, „sender.logo &amp;&amp; option.logo”.</summary>
    public string Condition { get; set; } = "";
    public bool Visible { get; set; } = true;
    public bool Printable { get; set; } = true;
    public bool Locked { get; set; }
    public int ZIndex { get; set; }
    public MarkStyle MarkStyle { get; set; } = MarkStyle.Cross;
    /// <summary>Jelölőnégyzetnél a keret is nyomtatódjon (üres papírra készült egyedi nyomtatványhoz).</summary>
    public bool DrawFrame { get; set; }
    public double StrokeWidth { get; set; } = 0.3;
    public string FillColor { get; set; } = "";
    /// <summary>Kép (relatív útvonal a sabloncsomagon belül vagy abszolút útvonal).</summary>
    public string ImagePath { get; set; } = "";
    /// <summary>Maximális karakterszám (pl. a hivatalos PDF mezőinek MaxLen értéke); túllépés figyelmeztetést ad.</summary>
    public int MaxChars { get; set; }
    /// <summary>Vonalkódnál a szimbólum (jelenleg Code128).</summary>
    public string BarcodeSymbology { get; set; } = "Code128";

    public TemplateElement Clone()
    {
        var c = (TemplateElement)MemberwiseClone();
        return c;
    }

    [JsonIgnore] public RectMm Bounds => new(X, Y, Width, Height);
}

public sealed class BackgroundSpec
{
    /// <summary>Fájl (PDF/PNG/JPEG/TIFF) – relatív a sablon könyvtárához, vagy abszolút.</summary>
    public string File { get; set; } = "";
    /// <summary>0-tól számozott oldal (PDF esetén).</summary>
    public int PageIndex { get; set; }
    /// <summary>A forrásoldalból kivágott terület bal felső sarka a forrás mm-koordinátáiban.</summary>
    public double CropX { get; set; }
    public double CropY { get; set; }
    /// <summary>A forrás 1 mm-e ennyi mm a sablonon (képeknél a valós méretből számolva).</summary>
    public double Scale { get; set; } = 1.0;
    /// <summary>Képforrás valós mérete mm-ben (raszterképnél kötelező; PDF-nél a PDF-ből jön).</summary>
    public double SourceWidthMm { get; set; }
    public double SourceHeightMm { get; set; }
    /// <summary>Forgatás 0/90/180/270 fokban (szkennelt kép elforgatására).</summary>
    public int RotationDeg { get; set; }
    /// <summary>Finom ferdeségkorrekció fokban.</summary>
    public double SkewDeg { get; set; }
    public double Opacity { get; set; } = 1.0;
    /// <summary>Hivatalos forrás URL-je (letöltés gomb).</summary>
    public string SourceUrl { get; set; } = "";

    [JsonIgnore] public bool IsPdf => File.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase);
    public BackgroundSpec Clone() => (BackgroundSpec)MemberwiseClone();
}

public sealed class TemplatePage
{
    public string Name { get; set; } = "Előlap";
    public BackgroundSpec? Background { get; set; }
    public List<TemplateElement> Elements { get; set; } = new();
    /// <summary>Hátlap: csak teljes (üres papírra) nyomtatásnál, kétoldalas módban.</summary>
    public bool IsBackSide { get; set; }
}

public sealed class PostalZone
{
    public ZoneKind Kind { get; set; }
    public string Label { get; set; } = "";
    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
    [JsonIgnore] public RectMm Bounds => new(X, Y, Width, Height);
}

public sealed class TemplatePrintSettings
{
    /// <summary>Javasolt tálca (pl. „Kézi adagoló”).</summary>
    public string PreferredTray { get; set; } = "";
    /// <summary>Papírtípus (pl. „Envelope”, „Plain”, „Labels”).</summary>
    public string MediaType { get; set; } = "";
    public bool PrePrintedPaper { get; set; }
    public bool Duplex { get; set; }
    public bool Color { get; set; }
    /// <summary>Fizikai lap elforgatása a logikai oldalhoz képest.</summary>
    public int RotationDeg { get; set; }
}

public sealed class TemplateMetadata
{
    public string SourceUrl { get; set; } = "";
    public string OfficialFormNumber { get; set; } = "";
    public string OfficialFormVersion { get; set; } = "";
    public DateTime? LastVerified { get; set; }
    public bool NeedsVerification { get; set; }
    public string VerificationNote { get; set; } = "";
    public string Author { get; set; } = "";
    /// <summary>Történeti sablon: a postai feladási munkafolyamatban nem használható.</summary>
    public bool Historical { get; set; }
}

public sealed class DocumentTemplate
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    public DocumentKind Kind { get; set; } = DocumentKind.Custom;
    /// <summary>Sablonverzió (pl. „1.0.0”). Felhasználói módosításnál nő.</summary>
    public string Version { get; set; } = "1.0.0";
    public bool BuiltIn { get; set; }
    /// <summary>Melyik beépített sablonból készült (frissítéskor nem írjuk felül a felhasználóét).</summary>
    public string BasedOn { get; set; } = "";
    /// <summary>Borítékkód (pl. „DL”), ha boríték.</summary>
    public string EnvelopeCode { get; set; } = "";
    public double WidthMm { get; set; }
    public double HeightMm { get; set; }
    public List<TemplatePage> Pages { get; set; } = new() { new TemplatePage() };
    public List<PostalZone> Zones { get; set; } = new();
    /// <summary>Ablakos boríték ablaka (ha van).</summary>
    public RectMm? Window { get; set; }
    public TemplatePrintSettings Print { get; set; } = new();
    public TemplateMetadata Metadata { get; set; } = new();
    public string Description { get; set; } = "";
    public DateTime UpdatedAt { get; set; } = DateTime.Now;

    [JsonIgnore] public SizeMm Size => new(WidthMm, HeightMm);
    [JsonIgnore] public TemplatePage Front => Pages[0];

    public IEnumerable<TemplateElement> AllElements => Pages.SelectMany(p => p.Elements);

    public TemplateElement? FindElement(string id) => AllElements.FirstOrDefault(e => e.Id == id);

    public DocumentTemplate DeepClone() => TemplateSerializer.Deserialize(TemplateSerializer.Serialize(this));

    public override string ToString() => Name;
}
