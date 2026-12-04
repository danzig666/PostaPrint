using PostaPrint.Core.Geometry;
using PostaPrint.Rendering;

namespace PostaPrint.Printing;

/// <summary>
/// Szimulált nyomtató: a feladatot XPS- és PDF-fájlba írja (ugyanazzal a FixedDocument-tel, mint a valódi nyomtatás).
/// Nyomtató nélküli teszteléshez és bemutatóhoz.
/// </summary>
public sealed class SimulatedPrintBackend(string outputDirectory) : IPrintBackend
{
    public const string PrinterName = "PostaPrint szimulált nyomtató (XPS/PDF fájlba)";
    public string Name => "Szimulált nyomtató";
    public string OutputDirectory { get; } = outputDirectory;
    public List<PrintJobRequest> History { get; } = new();
    /// <summary>Teszteléshez: a következő feladat hibával záruljon.</summary>
    public string? FailNextWith { get; set; }

    public IReadOnlyList<PrinterInfo> GetPrinters() =>
        new[] { new PrinterInfo(PrinterName, "PostaPrint", "FILE:", false, false, false, OutputDirectory) };

    public PrinterCapabilitiesInfo GetCapabilities(string printerName)
    {
        var c = new PrinterCapabilitiesInfo { SupportsCustomSize = true, SupportsDuplex = true, SupportsColor = true, MaxCopies = 99 };
        c.MediaSizes.Add(new MediaSizeOption("A4", 210, 297));
        c.MediaSizes.Add(new MediaSizeOption("A5", 148, 210));
        c.InputBins.Add(new InputBinOption("psk:AutoSelect", "Automatikus"));
        c.InputBins.Add(new InputBinOption("psk:Manual", "Kézi adagoló"));
        c.MediaTypes.AddRange(new[] { "Plain", "Envelope", "Label" });
        c.ImageableArea = new RectMm(0, 0, 210, 297);
        return c;
    }

    public async Task<PrintJobResult> PrintAsync(PrintJobRequest req, CancellationToken ct = default)
    {
        if (FailNextWith is { } fail)
        {
            FailNextWith = null;
            return new PrintJobResult { Outcome = PrintOutcome.Failed, Message = fail };
        }
        Directory.CreateDirectory(OutputDirectory);
        var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss_fff", System.Globalization.CultureInfo.InvariantCulture);
        var safe = PostaPrint.Core.Text.TextNormalizer.FileSafe(req.JobName, 60);
        var xpsPath = Path.Combine(OutputDirectory, $"{stamp}_{safe}.xps");
        var pdfPath = Path.ChangeExtension(xpsPath, ".pdf");
        var pages = req.Pages.Select(p => p.Page).ToList();
        var backgrounds = req.PrintBackground ? await WpfRenderer.PreloadBackgroundsAsync(pages, Math.Min(req.BackgroundDpi, 300)) : null;
        ct.ThrowIfCancellationRequested();
        var doc = PrintDocumentBuilder.Build(req, backgrounds);
        PrintDocumentBuilder.WriteXps(doc, xpsPath);

        // PDF ugyanazzal a fizikai lappal (forgatás + kalibráció).
        var extra = PrintDocumentBuilder.LogicalToSheet(req.LogicalSize, req.Profile.RotationDeg, req.Calibration);
        var sheet = PrintDocumentBuilder.PhysicalSize(req.LogicalSize, req.Profile.RotationDeg);
        var pdfPages = req.Pages.Select(p =>
        {
            var physical = new RenderedPage { Name = p.Page.Name, Size = sheet, IsBackSide = p.Page.IsBackSide };
            physical.Items.AddRange(p.Page.Items);
            var layers = p.Layers & ~RenderLayers.Guides;
            if (!req.PrintBackground) layers &= ~RenderLayers.Background;
            return new PdfRenderer.PageRequest(physical, layers, extra);
        });
        new PdfRenderer().Save(pdfPages, pdfPath, req.JobName);
        History.Add(req);
        return new PrintJobResult
        {
            Outcome = PrintOutcome.Simulated,
            Message = $"Szimulált nyomtatás: {Path.GetFileName(pdfPath)}",
            OutputFile = pdfPath,
            AcceptedMediaSize = sheet,
        };
    }

    public IReadOnlyList<QueueJobInfo> GetQueue(string printerName) => Array.Empty<QueueJobInfo>();
    public bool CancelJob(string printerName, int jobId) => false;

    public void OpenPrinterPreferences(string printerName) { }

    public void OpenQueueWindow(string printerName)
    {
        Directory.CreateDirectory(OutputDirectory);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", OutputDirectory) { UseShellExecute = true });
    }
}

/// <summary>Valódi és szimulált backend együtt: a szimulált nyomtató mindig elérhető a listában.</summary>
public sealed class CompositePrintBackend(WindowsPrintBackend windows, SimulatedPrintBackend simulated) : IPrintBackend
{
    public string Name => "Windows + szimulált";
    public SimulatedPrintBackend Simulated => simulated;
    private IPrintBackend For(string printer) =>
        string.Equals(printer, SimulatedPrintBackend.PrinterName, StringComparison.Ordinal) ? simulated : windows;

    public IReadOnlyList<PrinterInfo> GetPrinters() => windows.GetPrinters().Concat(simulated.GetPrinters()).ToList();
    public PrinterCapabilitiesInfo GetCapabilities(string printerName) => For(printerName).GetCapabilities(printerName);
    public Task<PrintJobResult> PrintAsync(PrintJobRequest request, CancellationToken ct = default) => For(request.Profile.PrinterName).PrintAsync(request, ct);
    public IReadOnlyList<QueueJobInfo> GetQueue(string printerName) => For(printerName).GetQueue(printerName);
    public bool CancelJob(string printerName, int jobId) => For(printerName).CancelJob(printerName, jobId);
    public void OpenPrinterPreferences(string printerName) => For(printerName).OpenPrinterPreferences(printerName);
    public void OpenQueueWindow(string printerName) => For(printerName).OpenQueueWindow(printerName);
}
