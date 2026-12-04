using PostaPrint.Core.Calibration;
using PostaPrint.Core.Geometry;
using PostaPrint.Core.Model;
using PostaPrint.Core.Text;
using PostaPrint.Data;
using PostaPrint.Printing;
using PostaPrint.Rendering;
using PostaPrint.Templates;

namespace PostaPrint.App.Services;

/// <summary>Egy küldeményhez tartozó, elrendezett dokumentum.</summary>
public sealed record PreparedDocument(DocumentKind Kind, DocumentTemplate Template, RenderedDocument Rendered)
{
    public string DisplayName => DocumentNames.Display(Kind, Template);
}

public enum PdfExportMode
{
    /// <summary>Teljes nyomtatvány (háttérrel), ahogy üres papírra nyomtatnánk.</summary>
    Full,
    /// <summary>Csak a kitöltött adatok (előnyomott nyomtatványra).</summary>
    DataOnly,
    /// <summary>Csak a borítékcímzés / címirat.</summary>
    AddressOnly,
}

public static class DocumentNames
{
    public static string Display(DocumentKind k, DocumentTemplate? t = null) => k switch
    {
        DocumentKind.Envelope => t != null && t.EnvelopeCode.Length > 0 ? $"Boríték ({t.EnvelopeCode})" : "Boríték",
        DocumentKind.PostingReceipt => "Feladóvevény",
        DocumentKind.InternationalReturnReceipt => "Nemzetközi tértivevény (CN 07)",
        DocumentKind.LegacyDomesticReturnReceipt => "Belföldi tértivevénylap (történeti)",
        DocumentKind.Label => "Etikett",
        DocumentKind.WindowInsert => "Címirat ablakos borítékhoz",
        DocumentKind.ImportedAddressLabel => "Importált címirat",
        DocumentKind.CalibrationPage => "Kalibrációs tesztoldal",
        _ => t?.Name ?? "Dokumentum",
    };

    public static string FileToken(DocumentKind k) => k switch
    {
        DocumentKind.Envelope => "Boritek",
        DocumentKind.PostingReceipt => "Feladoveveny",
        DocumentKind.InternationalReturnReceipt => "CN07",
        DocumentKind.Label => "Etikett",
        DocumentKind.WindowInsert => "Cimirat",
        DocumentKind.CalibrationPage => "Kalibracio",
        _ => "Dokumentum",
    };
}

/// <summary>
/// Dokumentumok előállítása: sablon kiválasztása, adatok, elrendezés, PDF-export és nyomtatási feladat.
/// Az előnézet, a PDF és a nyomtatás ugyanazt a <see cref="RenderedDocument"/>-et használja.
/// </summary>
public sealed class DocumentService(AppServices app)
{
    public DocumentOptions OptionsFor(Shipment s) => new()
    {
        ShowSender = s.EnvelopeOptions.ShowSender,
        ShowRecipient = s.EnvelopeOptions.ShowRecipient,
        ShowLogo = s.EnvelopeOptions.ShowLogo,
        ShowPostalMarks = s.EnvelopeOptions.ShowPostalMarks,
        BarcodeAllowed = app.Settings.BarcodeAllowed,
    };

    public DocumentData DataFor(Shipment s) => DocumentDataBuilder.Build(s, OptionsFor(s));

    public LayoutOptions LayoutOptionsFor(DocumentTemplate t, RenderLayers layers, bool backSides = false) => new()
    {
        Layers = layers,
        IncludeBackSides = backSides,
        TemplateDirectory = app.Templates.DirectoryOf(t),
        OfficialFormsDirectory = app.Paths.OfficialFormsDirectory,
        BuiltInFormsDirectory = OfficialForm.BuiltInDirectory,
    };

    /// <summary>A küldeményhez szükséges dokumentumtípusok nyomtatási sorrendben.</summary>
    public IReadOnlyList<DocumentKind> RequiredKinds(Shipment s) => ServiceRules.RequiredDocuments(s.Kind, s.EnvelopeOptions.Window);

    public PreparedDocument Prepare(Shipment s, DocumentKind kind, RenderLayers layers, bool backSides = false)
    {
        var t = app.Templates.For(kind, s);
        var rendered = LayoutEngine.Default.Layout(t, DataFor(s), LayoutOptionsFor(t, layers, backSides));
        return new PreparedDocument(kind, t, rendered);
    }

    public PreparedDocument PrepareTemplate(DocumentTemplate t, DocumentData data, RenderLayers layers, bool backSides = false) =>
        new(t.Kind, t, LayoutEngine.Default.Layout(t, data, LayoutOptionsFor(t, layers, backSides)));

    public static RenderLayers LayersFor(PdfExportMode mode, DocumentKind kind) => mode switch
    {
        PdfExportMode.Full => RenderLayers.PrintWithBackground,
        _ => RenderLayers.Print,
    };

    // ------------------------------------------------------------------ PDF

    public string SuggestFileName(Shipment s, DocumentKind kind, DocumentTemplate? t = null)
    {
        var size = kind == DocumentKind.Envelope ? EnvelopeSizes.Resolve(s.EnvelopeCode)?.Code ?? s.EnvelopeCode : t?.Size is { } sz ? $"{sz.Width:0}x{sz.Height:0}" : "";
        return FileNameTemplate.Build(app.Settings.FileNameTemplate, new Dictionary<string, string?>
        {
            ["datum"] = DateTime.Today.ToString("yyyy-MM-dd"),
            ["ido"] = DateTime.Now.ToString("HHmm"),
            ["felado"] = s.Sender.Name,
            ["cimzett"] = s.Recipient.Name,
            ["telepules"] = s.Recipient.Address.City,
            ["dokumentum"] = DocumentNames.FileToken(kind),
            ["meret"] = size,
            ["projekt"] = s.ProjectName,
            ["iktatoszam"] = s.FileNumber,
            ["azonosito"] = TrackingNumbers.Normalize(s.TrackingNumber),
            ["belso"] = s.InternalId,
        });
    }

    public string DefaultPdfDirectory(Shipment? s)
    {
        var root = !string.IsNullOrWhiteSpace(app.Settings.LastPdfDirectory) && Directory.Exists(app.Settings.LastPdfDirectory)
            ? app.Settings.LastPdfDirectory
            : !string.IsNullOrWhiteSpace(app.Settings.PdfDirectory) ? app.Settings.PdfDirectory : app.Paths.DocumentsDirectoryDefault;
        if (s == null) return root;
        var sub = FileNameTemplate.SubFolder(app.Settings.SubfolderBySender, app.Settings.SubfolderByProject, app.Settings.SubfolderByDate,
            s.Sender.Name, s.ProjectName, DateTime.Today);
        return string.IsNullOrEmpty(sub) ? root : Path.Combine(root, sub);
    }

    /// <summary>
    /// A legutóbbi mentési hely megjegyzése: ha a választott mappa az automatikus alkönyvtárban végződik
    /// (feladó/projekt/év-hónap), annak gyökerét jegyzi meg, hogy a következő export ne ágyazódjon egymásba.
    /// </summary>
    public string RootForRemember(string chosenDirectory, Shipment? s)
    {
        var dir = Path.TrimEndingDirectorySeparator(Path.GetFullPath(chosenDirectory));
        if (s == null) return dir;
        var sub = FileNameTemplate.SubFolder(app.Settings.SubfolderBySender, app.Settings.SubfolderByProject, app.Settings.SubfolderByDate,
            s.Sender.Name, s.ProjectName, DateTime.Today);
        if (string.IsNullOrEmpty(sub)) return dir;
        var suffix = Path.DirectorySeparatorChar + sub.Replace('/', Path.DirectorySeparatorChar).Trim(Path.DirectorySeparatorChar);
        return dir.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) ? dir[..^suffix.Length] : dir;
    }

    /// <summary>PDF a megadott dokumentumokból (vegyes oldalméretekkel). Oldalméret = dokumentumméret.</summary>
    public void SavePdf(IEnumerable<(PreparedDocument Doc, RenderLayers Layers)> docs, string path, string title)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var pages = docs.SelectMany(d => d.Doc.Rendered.Pages.Select(p => new PdfRenderer.PageRequest(p, d.Layers & ~RenderLayers.Guides)));
        new PdfRenderer().Save(pages, path, title);
    }

    public string ExportShipmentPdf(Shipment s, IEnumerable<DocumentKind> kinds, PdfExportMode mode, string path)
    {
        var docs = kinds.Select(k =>
        {
            var layers = LayersFor(mode, k);
            var backs = mode == PdfExportMode.Full && k is DocumentKind.PostingReceipt;
            return (Prepare(s, k, layers, backs), layers);
        }).ToList();
        SavePdf(docs, path, $"{s.InternalId} – {s.Recipient.Name}");
        return path;
    }

    // ------------------------------------------------------------ nyomtatás

    public PrintProfile ProfileFor(DocumentKind kind)
    {
        if (app.Settings.ProfileForDocument.TryGetValue(kind.ToString(), out var name) && app.PrintProfiles.Get(name) is { } p)
            return p;
        // Alapértelmezés: szimulált nyomtató (soha nem küldünk váratlanul valódi nyomtatóra).
        var def = kind switch
        {
            DocumentKind.Envelope => XeroxVersaLinkC7125.EnvelopeProfile(SimulatedPrintBackend.PrinterName),
            DocumentKind.PostingReceipt => XeroxVersaLinkC7125.PostingReceiptProfile(SimulatedPrintBackend.PrinterName),
            DocumentKind.InternationalReturnReceipt => XeroxVersaLinkC7125.Cn07Profile(SimulatedPrintBackend.PrinterName),
            _ => XeroxVersaLinkC7125.PlainA4Profile(SimulatedPrintBackend.PrinterName),
        };
        def.Name = $"Szimulált – {DocumentNames.Display(kind)}";
        return def;
    }

    public CalibrationKey CalibrationKeyFor(PrintProfile profile, DocumentTemplate t)
    {
        var driver = app.PrinterDriver(profile.PrinterName);
        var physical = PrintDocumentBuilder.PhysicalSize(t.Size, profile.RotationDeg);
        return new CalibrationKey(profile.PrinterName, driver, string.IsNullOrEmpty(profile.InputBin) ? profile.TrayDisplayName : profile.InputBin,
            CalibrationKey.SizeKey(physical), t.BasedOn.Length > 0 ? t.BasedOn : t.Id, profile.Feed.LeadingEdge);
    }

    /// <summary>A legspecifikusabb tárolt kalibráció: pontos kulcs, majd ugyanaz sablon nélkül.</summary>
    public CalibrationProfile CalibrationFor(PrintProfile profile, DocumentTemplate t)
    {
        var key = CalibrationKeyFor(profile, t);
        return app.Calibrations.Get(key) ?? app.Calibrations.Get(key with { TemplateId = "*" }) ?? CalibrationProfile.None;
    }

    public PrintJobRequest BuildJob(PreparedDocument doc, PrintProfile profile, string jobName, bool printBackground)
    {
        var layers = printBackground ? RenderLayers.PrintWithBackground : RenderLayers.Print;
        var req = new PrintJobRequest
        {
            JobName = jobName,
            Profile = profile,
            LogicalSize = doc.Template.Size,
            Calibration = CalibrationFor(profile, doc.Template),
            PrintBackground = printBackground,
        };
        // A hátlap (a hivatalos nyomtatvány tájékoztató oldala) csak teljes nyomtatványnál kerül a papírra:
        // kétoldalas profilnál a lap hátoldalára, egyébként külön lapként.
        foreach (var p in doc.Rendered.Pages.Where(p => printBackground || !p.IsBackSide))
            req.Pages.Add(new PrintJobPage { Page = p, Layers = layers });
        return req;
    }

    /// <summary>Papír- és nyomtatási terület-ellenőrzés a nyomtatás előtt.</summary>
    public List<ValidationIssue> CheckJob(PreparedDocument doc, PrintProfile profile, PrinterCapabilitiesInfo? caps)
    {
        var physical = PrintDocumentBuilder.PhysicalSize(doc.Template.Size, profile.RotationDeg);
        var issues = PaperCompatibility.Check(physical, profile, caps, doc.Kind == DocumentKind.Envelope ? doc.Template.EnvelopeCode : null).ToList();
        foreach (var p in doc.Rendered.Pages)
        {
            var toSheet = PrintDocumentBuilder.LogicalToSheet(doc.Template.Size, profile.RotationDeg, CalibrationProfile.None);
            var bounds = p.ElementBounds.Values.Select(toSheet.TransformBounds);
            issues.AddRange(PaperCompatibility.CheckImageableArea(bounds, physical, 4, 2, profile.Feed.LeadingEdge, physical.Width > physical.Height));
        }
        foreach (var i in doc.Rendered.Issues.Where(i => i.Severity >= Severity.Warning))
            issues.Add(new ValidationIssue(i.Severity, i.ToString()));
        return issues.DistinctBy(i => i.Message).ToList();
    }
}
