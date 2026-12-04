using System.Diagnostics;
using System.Globalization;
using System.Printing;
using System.Text;
using System.Windows.Xps;
using System.Xml;
using System.Xml.Linq;
using PostaPrint.Core.Geometry;
using PostaPrint.Rendering;

namespace PostaPrint.Printing;

/// <summary>
/// Windows natív nyomtatás (System.Printing: PrintQueue, PrintCapabilities, PrintTicket, XpsDocumentWriter).
/// A végleges papírméretet a meghajtó által validált PrintTicketből ellenőrzi, és jelzi, ha eltér.
/// Az egyedi méretet soha nem cseréli A4-re.
/// </summary>
public sealed class WindowsPrintBackend : IPrintBackend
{
    public string Name => "Windows nyomtatórendszer";

    private static readonly XNamespace Psf = "http://schemas.microsoft.com/windows/2003/08/printing/printschemaframework";
    private static readonly XNamespace Psk = "http://schemas.microsoft.com/windows/2003/08/printing/printschemakeywords";

    public static PrintQueue? FindQueue(string name)
    {
        var server = new LocalPrintServer();
        var queues = server.GetPrintQueues(new[] { EnumeratedPrintQueueTypes.Local, EnumeratedPrintQueueTypes.Connections });
        return queues.FirstOrDefault(q => string.Equals(q.FullName, name, StringComparison.OrdinalIgnoreCase)) ??
               queues.FirstOrDefault(q => string.Equals(q.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    public IReadOnlyList<PrinterInfo> GetPrinters()
    {
        var list = new List<PrinterInfo>();
        try
        {
            var server = new LocalPrintServer();
            string? def = null;
            try { def = LocalPrintServer.GetDefaultPrintQueue()?.FullName; } catch (PrintQueueException) { }
            foreach (var q in server.GetPrintQueues(new[] { EnumeratedPrintQueueTypes.Local, EnumeratedPrintQueueTypes.Connections }))
            {
                try
                {
                    q.Refresh();
                    list.Add(new PrinterInfo(q.FullName, q.QueueDriver?.Name ?? "", q.QueuePort?.Name ?? "",
                        q.FullName.StartsWith(@"\\", StringComparison.Ordinal) || (q.QueuePort?.Name ?? "").Contains("IP_", StringComparison.OrdinalIgnoreCase) ||
                        (q.QueuePort?.Name ?? "").StartsWith("WSD", StringComparison.OrdinalIgnoreCase),
                        string.Equals(q.FullName, def, StringComparison.OrdinalIgnoreCase), q.IsOffline, q.Location ?? ""));
                }
                catch (Exception ex) when (ex is PrintQueueException or PrintSystemException or InvalidOperationException)
                {
                    list.Add(new PrinterInfo(q.FullName, "", "", false, false, true, ""));
                }
            }
        }
        catch (PrintSystemException) { }
        return list;
    }

    public PrinterCapabilitiesInfo GetCapabilities(string printerName)
    {
        var info = new PrinterCapabilitiesInfo();
        try
        {
            var q = FindQueue(printerName) ?? throw new InvalidOperationException("A nyomtató nem található.");
            var caps = q.GetPrintCapabilities();
            foreach (var m in caps.PageMediaSizeCapability)
            {
                if (m.Width is { } w && m.Height is { } h)
                    info.MediaSizes.Add(new MediaSizeOption(m.PageMediaSizeName?.ToString() ?? "?", Units.DipToMm(w), Units.DipToMm(h), m.PageMediaSizeName?.ToString()));
            }
            info.SupportsDuplex = caps.DuplexingCapability.Any(d => d != Duplexing.OneSided && d != Duplexing.Unknown);
            info.SupportsColor = caps.OutputColorCapability.Contains(OutputColor.Color);
            info.MaxCopies = caps.MaxCopyCount ?? 1;
            foreach (var t in caps.PageMediaTypeCapability) info.MediaTypes.Add(t.ToString());
            if (caps.PageImageableArea is { } ia)
            {
                info.ImageableArea = new RectMm(Units.DipToMm(ia.OriginWidth), Units.DipToMm(ia.OriginHeight),
                    Units.DipToMm(ia.ExtentWidth), Units.DipToMm(ia.ExtentHeight));
            }
            var def = q.DefaultPrintTicket ?? q.UserPrintTicket;
            if (def?.PageMediaSize?.Width is { } dw && def.PageMediaSize.Height is { } dh)
                info.ImageableAreaPage = new SizeMm(Units.DipToMm(dw), Units.DipToMm(dh));

            // Eszközspecifikus tálcák és egyedi méret a PrintCapabilities XML-ből.
            using var ms = q.GetPrintCapabilitiesAsXml();
            var x = XDocument.Load(ms);
            foreach (var featureName in new[] { "psk:JobInputBin", "psk:DocumentInputBin", "psk:PageInputBin" })
            {
                var feature = FindFeature(x, featureName);
                if (feature == null) continue;
                foreach (var opt in feature.Elements(Psf + "Option"))
                {
                    var key = QualifiedKey(opt, (string?)opt.Attribute("name") ?? "");
                    var display = opt.Elements(Psf + "Property")
                        .FirstOrDefault(p => ((string?)p.Attribute("name"))?.EndsWith("DisplayName", StringComparison.Ordinal) == true)
                        ?.Element(Psf + "Value")?.Value ?? key;
                    if (key.Length > 0 && info.InputBins.All(b => b.Key != key))
                        info.InputBins.Add(new InputBinOption(key, display));
                }
                if (info.InputBins.Count > 0) break;
            }
            info.SupportsCustomSize = x.Descendants(Psf + "ParameterDef")
                .Any(p => ((string?)p.Attribute("name"))?.Contains("PageMediaSizeMediaSizeWidth", StringComparison.Ordinal) == true);
        }
        catch (Exception ex)
        {
            info.Error = ex.Message;
        }
        return info;
    }

    private static XElement? FindFeature(XDocument x, string qualifiedName) =>
        x.Root?.Elements(Psf + "Feature").FirstOrDefault(f => string.Equals((string?)f.Attribute("name"), qualifiedName, StringComparison.Ordinal))
        ?? x.Descendants(Psf + "Feature").FirstOrDefault(f => ((string?)f.Attribute("name"))?.EndsWith(qualifiedName.Split(':')[1], StringComparison.Ordinal) == true);

    /// <summary>
    /// Eszközspecifikus opciónév névtérrel: a „ns0002:BypassAsManual” előtag a PrintCapabilities dokumentumhoz
    /// kötött, ezért a kulcs a névtér URI-ját is tartalmazza („{uri}BypassAsManual”). A psk: opciók változatlanok.
    /// </summary>
    private static string QualifiedKey(XElement context, string name)
    {
        var i = name.IndexOf(':');
        if (i <= 0) return name;
        var prefix = name[..i];
        if (prefix == "psk") return name;
        var ns = context.GetNamespaceOfPrefix(prefix);
        return ns == null ? name : "{" + ns.NamespaceName + "}" + name[(i + 1)..];
    }

    public static string LocalNameOfKey(string key) =>
        key.StartsWith('{') ? key[(key.IndexOf('}') + 1)..] : key.Contains(':') ? key[(key.IndexOf(':') + 1)..] : key;

    /// <summary>A kért beállításokból PrintTicket készül, majd a meghajtóval validáltatjuk.</summary>
    public (PrintTicket Ticket, List<string> Warnings, SizeMm? Accepted) BuildTicket(PrintQueue q, PrintJobRequest req)
    {
        var warnings = new List<string>();
        var sheet = PrintDocumentBuilder.PhysicalSize(req.LogicalSize, req.Profile.RotationDeg);
        var (named, landscape) = MatchMediaSize(q, sheet);
        var t = new PrintTicket
        {
            // A nevesített méretek (pl. ISO DL) álló helyzetben vannak megadva: fekvő lapnál fekvő tájolás.
            PageOrientation = landscape ? PageOrientation.Landscape : PageOrientation.Portrait,
            CopyCount = Math.Max(1, req.Profile.Copies),
            Duplexing = req.Profile.Duplex ? Duplexing.TwoSidedLongEdge : Duplexing.OneSided,
            OutputColor = req.Profile.Color ? OutputColor.Color : OutputColor.Monochrome,
            // PageScalingFactor szándékosan nincs megadva: az XPS-oldal pontos méretű (100%), és egyes illesztők
            // (pl. Microsoft IPP Class Driver) a PageScaling ütközésfeloldásakor az egyedi papírméretet alapértékre állítják.
        };
        if (named != null) t.PageMediaSize = named;
        var mt = ParseMediaType(req.Profile.MediaType);
        // Az illesztő saját papírtípusa (pl. „ns0001:EnvelopeMedia”), ha a szabványos nincs a kínálatában.
        var deviceMediaKey = mt != null ? DeviceMediaTypeKey(q, mt.Value) : null;
        if (deviceMediaKey != null) t = WithFeatureOption(t, "psk:PageMediaType", deviceMediaKey);
        else if (mt != null) t.PageMediaType = mt;

        // Nincs nevesített méret: egyedi méret (psk:CustomMediaSize, mikronban), ha a meghajtó támogatja.
        if (named == null) t = WithCustomMediaSize(t, sheet);
        // Eszközspecifikus tálca: a PrintTicket XML-be írjuk.
        if (!string.IsNullOrWhiteSpace(req.Profile.InputBin))
            t = WithInputBin(t, req.Profile.InputBin);

        var baseTicket = q.UserPrintTicket ?? q.DefaultPrintTicket;
        var result = q.MergeAndValidatePrintTicket(baseTicket, t);
        var valid = result.ValidatedPrintTicket;
        if (result.ConflictStatus == ConflictStatus.ConflictResolved)
            warnings.Add("A nyomtatóillesztő egyes beállításokat módosított (ütközésfeloldás). Ellenőrizze a papírméretet és a tálcát.");

        SizeMm? accepted = null;
        if (valid.PageMediaSize?.Width is { } w && valid.PageMediaSize.Height is { } h)
        {
            accepted = new SizeMm(Units.DipToMm(w), Units.DipToMm(h));
            if (!accepted.Value.MatchesIgnoringOrientation(sheet, 1.0))
                warnings.Add($"A meghajtó {accepted} papírméretet fogadott el a kért {sheet} helyett. " +
                             "Állítson be egyedi papírméretet a nyomtató beállításaiban (és a kezelőpanelen), mert a méret nem egyezik.");
        }
        if (deviceMediaKey != null)
        {
            if (!TicketXml(valid).Contains(LocalNameOfKey(deviceMediaKey), StringComparison.Ordinal))
                warnings.Add($"A meghajtó nem fogadta el a kért papírtípust ({req.Profile.MediaType}). Borítéknál állítsa a tálca papírtípusát a kezelőpanelen borítékra.");
        }
        else if (mt != null && valid.PageMediaType != mt)
            warnings.Add($"A meghajtó nem fogadta el a kért papírtípust ({req.Profile.MediaType}); a nyomtatás „{valid.PageMediaType}” típussal megy. " +
                         "Borítéknál állítsa a tálca papírtípusát a kezelőpanelen (vagy a nyomtató beállításaiban) borítékra.");
        if (req.Profile.Duplex && valid.Duplexing == Duplexing.OneSided)
            warnings.Add("A meghajtó nem fogadta el a kétoldalas nyomtatást.");
        if (!string.IsNullOrWhiteSpace(req.Profile.InputBin))
        {
            var xml = TicketXml(valid);
            if (!xml.Contains(LocalNameOfKey(req.Profile.InputBin), StringComparison.Ordinal))
                warnings.Add($"A kért tálca ({req.Profile.TrayDisplayName}) nem került be a végleges nyomtatási beállításba. Válassza ki a nyomtató beállításaiban.");
        }
        return (valid, warnings, accepted);
    }

    /// <summary>Nevesített papírméret keresése tájolástól függetlenül (pl. ISO DL 110 × 220 egy 220 × 110-es laphoz).</summary>
    private static (PageMediaSize? Size, bool Landscape) MatchMediaSize(PrintQueue q, SizeMm sheet)
    {
        try
        {
            var caps = q.GetPrintCapabilities();
            foreach (var m in caps.PageMediaSizeCapability)
            {
                if (m.Width is not { } w || m.Height is not { } h || m.PageMediaSizeName is not { } n) continue;
                var s = new SizeMm(Units.DipToMm(w), Units.DipToMm(h));
                if (Math.Abs(s.Width - sheet.Width) < 0.8 && Math.Abs(s.Height - sheet.Height) < 0.8)
                    return (new PageMediaSize(n, w, h), false);
                if (Math.Abs(s.Width - sheet.Height) < 0.8 && Math.Abs(s.Height - sheet.Width) < 0.8)
                    return (new PageMediaSize(n, w, h), true);
            }
        }
        catch (PrintQueueException) { }
        catch (PrintSystemException) { }
        return (null, false);
    }

    /// <summary>Egyedi papírméret a Print Schema szerint: psk:CustomMediaSize + szélesség/magasság paraméter (mikron).</summary>
    public static PrintTicket WithCustomMediaSize(PrintTicket t, SizeMm sheet)
    {
        using var ms = t.GetXmlStream();
        var x = XDocument.Load(ms);
        var root = x.Root!;
        XNamespace psk = "http://schemas.microsoft.com/windows/2003/08/printing/printschemakeywords";
        XNamespace xsi = "http://www.w3.org/2001/XMLSchema-instance";
        if (root.GetPrefixOfNamespace(psk) == null) root.SetAttributeValue(XNamespace.Xmlns + "psk", psk.NamespaceName);
        if (root.GetPrefixOfNamespace(xsi) == null) root.SetAttributeValue(XNamespace.Xmlns + "xsi", xsi.NamespaceName);
        if (root.GetPrefixOfNamespace("http://www.w3.org/2001/XMLSchema") == null) root.SetAttributeValue(XNamespace.Xmlns + "xsd", "http://www.w3.org/2001/XMLSchema");
        root.Elements(Psf + "Feature").Where(f => (string?)f.Attribute("name") == "psk:PageMediaSize").Remove();
        root.Elements(Psf + "ParameterInit").Where(p => ((string?)p.Attribute("name"))?.StartsWith("psk:PageMediaSizeMediaSize", StringComparison.Ordinal) == true).Remove();
        XElement Scored(string prop, string param) => new(Psf + "ScoredProperty", new XAttribute("name", prop), new XElement(Psf + "ParameterRef", new XAttribute("name", param)));
        root.Add(new XElement(Psf + "Feature", new XAttribute("name", "psk:PageMediaSize"),
            new XElement(Psf + "Option", new XAttribute("name", "psk:CustomMediaSize"),
                Scored("psk:MediaSizeWidth", "psk:PageMediaSizeMediaSizeWidth"),
                Scored("psk:MediaSizeHeight", "psk:PageMediaSizeMediaSizeHeight"))));
        XElement Init(string name, double mm) => new(Psf + "ParameterInit", new XAttribute("name", name),
            new XElement(Psf + "Value", new XAttribute(xsi + "type", "xsd:integer"), ((int)Math.Round(mm * 1000)).ToString(CultureInfo.InvariantCulture)));
        root.Add(Init("psk:PageMediaSizeMediaSizeWidth", sheet.Width));
        root.Add(Init("psk:PageMediaSizeMediaSizeHeight", sheet.Height));
        var outMs = new MemoryStream();
        using (var w = XmlWriter.Create(outMs, new XmlWriterSettings { Encoding = new UTF8Encoding(false) })) x.Save(w);
        outMs.Position = 0;
        return new PrintTicket(outMs);
    }

    /// <summary>
    /// Ha a meghajtó a kért szabványos papírtípust nem kínálja, de van azonos jelentésű saját opciója
    /// (pl. boríték: „EnvelopeMedia”), annak névtérrel minősített kulcsa; egyébként null.
    /// </summary>
    private static string? DeviceMediaTypeKey(PrintQueue q, PageMediaType requested)
    {
        try
        {
            using var ms = q.GetPrintCapabilitiesAsXml();
            var x = XDocument.Load(ms);
            var feature = FindFeature(x, "psk:PageMediaType");
            if (feature == null) return null;
            var options = feature.Elements(Psf + "Option").Select(o => (Key: QualifiedKey(o, (string?)o.Attribute("name") ?? ""), El: o)).ToList();
            var standard = "psk:" + requested;
            if (options.Any(o => o.Key == standard)) return null; // szabványos opció elérhető
            var word = requested.ToString().StartsWith("Envelope", StringComparison.Ordinal) ? "Envelope"
                : requested == PageMediaType.Label ? "Label" : requested == PageMediaType.CardStock ? "Card" : null;
            if (word == null) return null;
            return options.Select(o => o.Key).FirstOrDefault(k => LocalNameOfKey(k).Contains(word, StringComparison.OrdinalIgnoreCase));
        }
        catch (PrintQueueException) { return null; }
        catch (PrintSystemException) { return null; }
    }

    private static PageMediaType? ParseMediaType(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var k = s.Trim().ToLowerInvariant();
        if (k.Contains("envelope") || k.Contains("boríték")) return PageMediaType.EnvelopePlain;
        if (k.Contains("label") || k.Contains("etikett") || k.Contains("címke")) return PageMediaType.Label;
        if (k.Contains("card") || k.Contains("karton")) return PageMediaType.CardStock;
        if (k.Contains("plain") || k.Contains("sima")) return PageMediaType.Plain;
        return Enum.TryParse<PageMediaType>(s, true, out var r) ? r : null;
    }

    private static string TicketXml(PrintTicket t)
    {
        using var ms = t.GetXmlStream();
        return new StreamReader(ms, Encoding.UTF8).ReadToEnd();
    }

    /// <summary>JobInputBin opció beírása a PrintTicket XML-be (eszközspecifikus tálcanév, pl. „ns0000:ManualFeed”).</summary>
    public static PrintTicket WithInputBin(PrintTicket t, string optionName) =>
        WithFeatureOption(t, "psk:JobInputBin", optionName, "psk:JobInputBin", "psk:PageInputBin", "psk:DocumentInputBin");

    /// <summary>Tetszőleges Print Schema jellemző beállítása eszközspecifikus („{uri}Név”) vagy psk: opcióval.</summary>
    public static PrintTicket WithFeatureOption(PrintTicket t, string feature, string optionName, params string[] replaceFeatures)
    {
        using var ms = t.GetXmlStream();
        var x = XDocument.Load(ms);
        var root = x.Root!;
        // Az opció névterét a jegyben deklarálni kell: „{uri}Név” kulcsnál saját előtaggal.
        if (optionName.StartsWith('{'))
        {
            var uri = optionName[1..optionName.IndexOf('}')];
            var prefixForNs = root.GetPrefixOfNamespace(uri);
            if (prefixForNs == null)
            {
                // Egyedi előtag: egy már deklarált előtag felülírása más opció névterét rontaná el.
                var n = 0;
                do prefixForNs = "pp" + n++; while (root.GetNamespaceOfPrefix(prefixForNs) != null);
                root.SetAttributeValue(XNamespace.Xmlns + prefixForNs, uri);
            }
            optionName = prefixForNs + ":" + LocalNameOfKey(optionName);
        }
        var prefix = optionName.Contains(':') ? optionName.Split(':')[0] : "psk";
        if (prefix != "psk" && root.GetNamespaceOfPrefix(prefix) == null)
            return t; // ismeretlen névtér: nem módosítjuk, a felhasználó a meghajtóban választ
        foreach (var name in replaceFeatures.Append(feature).Distinct())
            root.Elements(Psf + "Feature").Where(f => (string?)f.Attribute("name") == name).Remove();
        root.Add(new XElement(Psf + "Feature", new XAttribute("name", feature),
            new XElement(Psf + "Option", new XAttribute("name", optionName))));
        var outMs = new MemoryStream();
        using (var w = XmlWriter.Create(outMs, new XmlWriterSettings { Encoding = new UTF8Encoding(false) })) x.Save(w);
        outMs.Position = 0;
        return new PrintTicket(outMs);
    }

    public async Task<PrintJobResult> PrintAsync(PrintJobRequest req, CancellationToken ct = default)
    {
        try
        {
            var q = FindQueue(req.Profile.PrinterName);
            if (q == null)
                return new PrintJobResult { Outcome = PrintOutcome.Failed, Message = $"A(z) „{req.Profile.PrinterName}” nyomtató nem található." };
            q.Refresh();
            if (q.IsOffline || q.IsInError || q.IsPaperJammed || q.IsOutOfPaper)
            {
                var state = q.IsOffline ? "offline" : q.IsPaperJammed ? "papírelakadás" : q.IsOutOfPaper ? "kifogyott a papír" : "hibaállapot";
                return new PrintJobResult { Outcome = PrintOutcome.Failed, Message = $"A nyomtató nem áll készen ({state})." };
            }
            var pages = req.Pages.Select(p => p.Page).ToList();
            var backgrounds = req.PrintBackground ? await WpfRenderer.PreloadBackgroundsAsync(pages, req.BackgroundDpi) : null;
            ct.ThrowIfCancellationRequested();
            var (ticket, warnings, accepted) = BuildTicket(q, req);
            var doc = PrintDocumentBuilder.Build(req, backgrounds);
            var writer = PrintQueue.CreateXpsDocumentWriter(q);
            q.CurrentJobSettings.Description = req.JobName;
            writer.Write(doc, ticket);
            var res = new PrintJobResult
            {
                Outcome = PrintOutcome.Submitted,
                Message = $"A feladat a(z) {q.FullName} nyomtatási sorába került ({pages.Count} oldal).",
                AcceptedMediaSize = accepted,
                TicketSnapshot = TicketXml(ticket),
            };
            res.Warnings.AddRange(warnings);
            return res;
        }
        catch (OperationCanceledException)
        {
            return new PrintJobResult { Outcome = PrintOutcome.Cancelled, Message = "A nyomtatás megszakítva." };
        }
        catch (Exception ex) when (ex is PrintSystemException or PrintingCanceledException or InvalidOperationException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            return new PrintJobResult { Outcome = PrintOutcome.Failed, Message = "Nyomtatási hiba: " + ex.Message };
        }
    }

    public IReadOnlyList<QueueJobInfo> GetQueue(string printerName)
    {
        var list = new List<QueueJobInfo>();
        try
        {
            var q = FindQueue(printerName);
            if (q == null) return list;
            q.Refresh();
            foreach (var j in q.GetPrintJobInfoCollection())
            {
                j.Refresh();
                list.Add(new QueueJobInfo(j.JobIdentifier, j.Name ?? "", j.JobStatus.ToString(), j.NumberOfPages, j.TimeJobSubmitted.ToLocalTime(), j.Submitter ?? ""));
            }
        }
        catch (Exception ex) when (ex is PrintSystemException or InvalidOperationException) { }
        return list;
    }

    public bool CancelJob(string printerName, int jobId)
    {
        try
        {
            var q = FindQueue(printerName);
            var job = q?.GetJob(jobId);
            if (job == null) return false;
            job.Cancel();
            return true;
        }
        catch (Exception ex) when (ex is PrintSystemException or InvalidOperationException)
        {
            return false;
        }
    }

    public void OpenPrinterPreferences(string printerName) => RunPrintUi("/e", printerName);
    public void OpenQueueWindow(string printerName) => RunPrintUi("/o", printerName);

    private static void RunPrintUi(string verb, string printerName)
    {
        var psi = new ProcessStartInfo("rundll32.exe") { UseShellExecute = false };
        psi.ArgumentList.Add("printui.dll,PrintUIEntry");
        psi.ArgumentList.Add(verb);
        psi.ArgumentList.Add("/n");
        psi.ArgumentList.Add(printerName);
        Process.Start(psi);
    }
}
