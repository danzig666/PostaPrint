using PostaPrint.Core.Calibration;
using PostaPrint.Core.Geometry;
using PostaPrint.Core.Model;

namespace PostaPrint.Printing;

/// <summary>Egy tálca konzervatív gyári korlátai.</summary>
public sealed record TrayLimits(string Name, SizeMm MinCustom, SizeMm MaxCustom, IReadOnlyList<string> SupportedEnvelopes, bool EnvelopesAllowed, int Capacity, string Source)
{
    public bool FitsCustom(SizeMm s)
    {
        // A tálcák a rövid/hosszú oldalra adnak határt: tájolástól függetlenül vizsgáljuk.
        var shortSide = Math.Min(s.Width, s.Height); var longSide = Math.Max(s.Width, s.Height);
        var minShort = Math.Min(MinCustom.Width, MinCustom.Height); var minLong = Math.Max(MinCustom.Width, MinCustom.Height);
        var maxShort = Math.Min(MaxCustom.Width, MaxCustom.Height); var maxLong = Math.Max(MaxCustom.Width, MaxCustom.Height);
        return shortSide >= minShort - 0.05 && longSide >= minLong - 0.05 && shortSide <= maxShort + 0.05 && longSide <= maxLong + 0.05;
    }
}

public sealed class HardwarePreset
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public IReadOnlyList<TrayLimits> Trays { get; init; } = Array.Empty<TrayLimits>();
    /// <summary>Nem nyomtatható margók: vezető él / többi él (mm).</summary>
    public double LeadingEdgeMarginMm { get; init; }
    public double OtherEdgesMarginMm { get; init; }
    public string ManualUrl { get; init; } = "";
    public string Notes { get; init; } = "";
}

/// <summary>
/// Xerox VersaLink C7125 (C71XX MFP User Guide alapján). Konzervatív gyári kiindulási értékek,
/// nem helyettesítik a nyomtatóillesztő tényleges képességeit. Forrás: docs/forrasok-es-meresek.md, 8. pont.
/// </summary>
public static class XeroxVersaLinkC7125
{
    public const string PresetId = "xerox-versalink-c7125";
    public const string ManualUrl = "https://download.support.xerox.com/pub/docs/VLC70XX/userdocs/any-os/en_GB/VersaLink_C71XX_mfp_ug_en-US.pdf";

    public static readonly TrayLimits Bypass = new(
        "Kézi adagoló (Bypass / 5. tálca)",
        new SizeMm(105, 135), new SizeMm(297, 432),
        new[] { "DL", "C6", "C5", "Monarch", "US10" },
        true, 100, "Kézikönyv 165–166. o.");

    public static readonly TrayLimits EnvelopeTray = new(
        "Opcionális borítéktálca (1. tálca helyén)",
        new SizeMm(98, 148), new SizeMm(162, 241),
        new[] { "Monarch", "US10", "DL", "C5" },
        true, 50, "Kézikönyv 184–186. o. (kapacitás: konzervatív 50 db)");

    public static readonly TrayLimits Trays1to4 = new(
        "1–4. tálca",
        new SizeMm(139.7, 182), new SizeMm(297, 432),
        Array.Empty<string>(), false, 520, "Kézikönyv 164–166. o.");

    public static HardwarePreset Preset { get; } = new()
    {
        Id = PresetId,
        Name = "Xerox VersaLink C7125",
        Trays = new[] { Bypass, EnvelopeTray, Trays1to4 },
        LeadingEdgeMarginMm = 4,
        OtherEdgesMarginMm = 2,
        ManualUrl = ManualUrl,
        Notes = "A C4 boríték egyik tálcánál sem szerepel a kézikönyvben. Ablakos, fémkapcsos, öntapadó csíkos boríték nem használható (161., 182. o.). " +
                "Egyedi méretet a meghajtóban és a kezelőpanelen is azonos értékkel kell beállítani (155–157. o.).",
    };

    public static FeedInstruction BypassEnvelope() => new()
    {
        Tray = "Kézi adagoló",
        PrintSideUp = false,
        LeadingEdge = FeedEdge.LongEdge,
        TopEdgeDirection = "a boríték hosszú éle lép be először",
        Flap = "zárva, fülével felfelé (a címoldal lefelé néz); a fül éle az ábra szerint elöl – próbanyomattal ellenőrizze",
        DriverOrientation = "Fekvő",
        Note = "A meghajtóban papírtípusnak „Boríték” (Envelope) legyen kiválasztva. Nyitott füllel adagolva válassza a „Kép elforgatása 180°” beállítást.",
        Source = "Xerox VersaLink C71XX kézikönyv, 182–184., 239. o.",
        IsEnvelope = true,
    };

    public static FeedInstruction EnvelopeTrayFeed() => new()
    {
        Tray = "Borítéktálca",
        PrintSideUp = false,
        LeadingEdge = FeedEdge.LongEdge,
        TopEdgeDirection = "fül balra",
        Flap = "zárva, balra",
        DriverOrientation = "Fekvő",
        Note = "Legfeljebb 50 boríték. A kezelőpanelen erősítse meg a méretet.",
        Source = "Xerox VersaLink C71XX kézikönyv, 185. o.",
        IsEnvelope = true,
    };

    public static FeedInstruction BypassPaperSimplex() => new()
    {
        Tray = "Kézi adagoló",
        PrintSideUp = false,
        LeadingEdge = FeedEdge.ShortEdge,
        TopEdgeDirection = "rövid él adagolásnál a lap teteje jobbra",
        DriverOrientation = "A dokumentum tájolása szerint",
        Note = "Egyoldalas nyomtatásnál a nyomtatandó oldal lefelé néz.",
        Source = "Xerox VersaLink C71XX kézikönyv, 176–179. o.",
    };

    public static PrintProfile PostingReceiptProfile(string printerName = "") => new()
    {
        Name = "Xerox C7125 – Feladóvevény (kézi adagoló, előnyomtatott)",
        PrinterName = printerName,
        TrayDisplayName = "Kézi adagoló",
        MediaType = "Plain",
        PrePrinted = true,
        Duplex = false,
        Color = false,
        Feed = BypassPaperSimplex(),
        ForDocument = DocumentKind.PostingReceipt,
        HardwarePreset = PresetId,
    };

    public static PrintProfile EnvelopeProfile(string printerName = "", bool envelopeTray = false) => new()
    {
        Name = envelopeTray ? "Xerox C7125 – Boríték (borítéktálca)" : "Xerox C7125 – Boríték (kézi adagoló)",
        PrinterName = printerName,
        TrayDisplayName = envelopeTray ? "Borítéktálca" : "Kézi adagoló",
        MediaType = "Envelope",
        Duplex = false,
        Color = false,
        Feed = envelopeTray ? EnvelopeTrayFeed() : BypassEnvelope(),
        ForDocument = DocumentKind.Envelope,
        HardwarePreset = PresetId,
    };

    public static PrintProfile Cn07Profile(string printerName = "") => new()
    {
        Name = "Xerox C7125 – CN 07 tértivevény (kézi adagoló)",
        PrinterName = printerName,
        TrayDisplayName = "Kézi adagoló",
        MediaType = "Plain",
        PrePrinted = true,
        Feed = BypassPaperSimplex(),
        ForDocument = DocumentKind.InternationalReturnReceipt,
        HardwarePreset = PresetId,
    };

    public static PrintProfile PlainA4Profile(string printerName = "") => new()
    {
        Name = "Xerox C7125 – A4 sima papír (1. tálca)",
        PrinterName = printerName,
        TrayDisplayName = "1. tálca",
        MediaType = "Plain",
        Feed = new FeedInstruction { Tray = "1. tálca", PrintSideUp = true, LeadingEdge = FeedEdge.LongEdge, TopEdgeDirection = "a lap teteje hátrafelé", DriverOrientation = "Álló", Source = "Kézikönyv 173. o." },
        ForDocument = DocumentKind.WindowInsert,
        HardwarePreset = PresetId,
    };
}

public static class GenericProfiles
{
    public static PrintProfile Envelope(string printer) => new()
    {
        Name = "Általános – Boríték (kézi adagoló)",
        PrinterName = printer,
        TrayDisplayName = "Kézi adagoló",
        MediaType = "Envelope",
        Feed = new FeedInstruction
        {
            Tray = "Kézi adagoló", PrintSideUp = false, LeadingEdge = FeedEdge.ShortEdge, TopEdgeDirection = "lásd a nyomtató kézikönyvét",
            DriverOrientation = "Fekvő", Source = "felhasználói beállítás – ellenőrizze a nyomtató kézikönyvében", IsEnvelope = true,
        },
        ForDocument = DocumentKind.Envelope,
    };

    public static PrintProfile Form(string printer, DocumentKind kind) => new()
    {
        Name = $"Általános – {ShipmentNames.Display(kind)}",
        PrinterName = printer,
        TrayDisplayName = "Kézi adagoló",
        MediaType = "Plain",
        PrePrinted = kind is DocumentKind.PostingReceipt or DocumentKind.InternationalReturnReceipt,
        Feed = new FeedInstruction { Tray = "Kézi adagoló", TopEdgeDirection = "lásd a nyomtató kézikönyvét", Source = "felhasználói beállítás" },
        ForDocument = kind,
    };
}

/// <summary>Papírméret–nyomtató kompatibilitás vizsgálata (gyári preset + illesztő képességei alapján).</summary>
public static class PaperCompatibility
{
    public static IReadOnlyList<ValidationIssue> Check(SizeMm size, PrintProfile profile, PrinterCapabilitiesInfo? caps, string? envelopeCode = null)
    {
        var issues = new List<ValidationIssue>();
        if (profile.HardwarePreset == XeroxVersaLinkC7125.PresetId)
        {
            var tray = profile.TrayDisplayName.Contains("boríték", StringComparison.OrdinalIgnoreCase) ? XeroxVersaLinkC7125.EnvelopeTray
                : profile.TrayDisplayName.Contains("kézi", StringComparison.OrdinalIgnoreCase) ? XeroxVersaLinkC7125.Bypass
                : XeroxVersaLinkC7125.Trays1to4;
            if (!tray.FitsCustom(size))
                issues.Add(new(Severity.Warning,
                    $"A {size} méret kívül esik a(z) {tray.Name} gyári tartományán ({tray.MinCustom} – {tray.MaxCustom}, {tray.Source})."));
            if (envelopeCode != null)
            {
                if (!tray.EnvelopesAllowed)
                    issues.Add(new(Severity.Error, $"A(z) {tray.Name} borítékot nem támogat ({tray.Source})."));
                else if (!tray.SupportedEnvelopes.Contains(envelopeCode, StringComparer.OrdinalIgnoreCase))
                    issues.Add(new(Severity.Warning,
                        $"A(z) {envelopeCode} boríték a gyári listában nem szerepel ehhez a tálcához ({tray.Source}); próbanyomattal ellenőrizze."));
                if (string.Equals(envelopeCode, "C4", StringComparison.OrdinalIgnoreCase))
                    issues.Add(new(Severity.Warning, "A C4 borítékot a Xerox VersaLink C71XX kézikönyve egyik tálcához sem sorolja fel."));
            }
            if (profile.Duplex && (envelopeCode != null || profile.MediaType.Contains("label", StringComparison.OrdinalIgnoreCase)))
                issues.Add(new(Severity.Error, "Borítékra és etikettre csak egyoldalas nyomtatás lehetséges."));
        }
        if (caps != null && caps.Error == null)
        {
            var named = caps.MediaSizes.Any(m => m.Size.MatchesIgnoringOrientation(size, 1.0));
            if (!named && !caps.SupportsCustomSize)
                issues.Add(new(Severity.Warning,
                    $"A nyomtatóillesztő nem jelez {size} papírméretet, és egyedi méretet sem hirdet. Állítsa be a meghajtóban egyedi méretként."));
        }
        return issues;
    }

    /// <summary>A tartalom nem nyomtatható margóba esik-e.</summary>
    public static IReadOnlyList<ValidationIssue> CheckImageableArea(IEnumerable<RectMm> contentBounds, SizeMm sheet, double leading, double other, FeedEdge feed, bool landscapeSheet)
    {
        var issues = new List<ValidationIssue>();
        // Az adagolás iránya szerint a vezető él: rövid élnél a lap rövid (felső) éle, hosszú élnél a hosszú éle.
        var top = other; var left = other; var right = other; var bottom = other;
        var leadingIsShortSide = feed == FeedEdge.ShortEdge;
        var topIsShort = sheet.Width <= sheet.Height;
        if (leadingIsShortSide == topIsShort) top = leading; else left = leading;
        var printable = new RectMm(left, top, sheet.Width - left - right, sheet.Height - top - bottom);
        foreach (var b in contentBounds)
        {
            if (!printable.Contains(b, 0.01))
            {
                issues.Add(new(Severity.Warning,
                    $"Egyes elemek a nem nyomtatható margóba esnek (nyomtatható terület: {printable}); ezek levágódhatnak."));
                break;
            }
        }
        return issues;
    }
}
