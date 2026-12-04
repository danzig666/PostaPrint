using System.Diagnostics;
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

    private static PrintQueue? FindQueue(string name)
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
                    var key = (string?)opt.Attribute("name") ?? "";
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

    /// <summary>A kért beállításokból PrintTicket készül, majd a meghajtóval validáltatjuk.</summary>
    public (PrintTicket Ticket, List<string> Warnings, SizeMm? Accepted) BuildTicket(PrintQueue q, PrintJobRequest req)
    {
        var warnings = new List<string>();
        var sheet = PrintDocumentBuilder.PhysicalSize(req.LogicalSize, req.Profile.RotationDeg);
        var t = new PrintTicket
        {
            PageMediaSize = MatchMediaSize(q, sheet),
            PageOrientation = PageOrientation.Portrait,
            CopyCount = Math.Max(1, req.Profile.Copies),
            Duplexing = req.Profile.Duplex ? Duplexing.TwoSidedLongEdge : Duplexing.OneSided,
            OutputColor = req.Profile.Color ? OutputColor.Color : OutputColor.Monochrome,
            PageScalingFactor = 100,
        };
        var mt = ParseMediaType(req.Profile.MediaType);
        if (mt != null) t.PageMediaType = mt;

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
        if (req.Profile.Duplex && valid.Duplexing == Duplexing.OneSided)
            warnings.Add("A meghajtó nem fogadta el a kétoldalas nyomtatást.");
        if (!string.IsNullOrWhiteSpace(req.Profile.InputBin))
        {
            var xml = TicketXml(valid);
            if (!xml.Contains(req.Profile.InputBin.Split(':').Last(), StringComparison.Ordinal))
                warnings.Add($"A kért tálca ({req.Profile.TrayDisplayName}) nem került be a végleges nyomtatási beállításba. Válassza ki a nyomtató beállításaiban.");
        }
        return (valid, warnings, accepted);
    }

    private static PageMediaSize MatchMediaSize(PrintQueue q, SizeMm sheet)
    {
        try
        {
            var caps = q.GetPrintCapabilities();
            foreach (var m in caps.PageMediaSizeCapability)
            {
                if (m.Width is { } w && m.Height is { } h && m.PageMediaSizeName is { } n)
                {
                    var s = new SizeMm(Units.DipToMm(w), Units.DipToMm(h));
                    if (Math.Abs(s.Width - sheet.Width) < 0.8 && Math.Abs(s.Height - sheet.Height) < 0.8)
                        return new PageMediaSize(n, w, h);
                }
            }
        }
        catch (Exception) { }
        return new PageMediaSize(Units.MmToDip(sheet.Width), Units.MmToDip(sheet.Height));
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
    public static PrintTicket WithInputBin(PrintTicket t, string optionName)
    {
        using var ms = t.GetXmlStream();
        var x = XDocument.Load(ms);
        var root = x.Root!;
        // Az opció névterének előtagját a dokumentumban deklarálni kell.
        var prefix = optionName.Contains(':') ? optionName.Split(':')[0] : "psk";
        if (prefix != "psk" && root.GetNamespaceOfPrefix(prefix) == null)
            return t; // ismeretlen névtér: nem módosítjuk, a felhasználó a meghajtóban választ
        foreach (var name in new[] { "psk:JobInputBin", "psk:PageInputBin", "psk:DocumentInputBin" })
            root.Elements(Psf + "Feature").Where(f => (string?)f.Attribute("name") == name).Remove();
        root.Add(new XElement(Psf + "Feature", new XAttribute("name", "psk:JobInputBin"),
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
