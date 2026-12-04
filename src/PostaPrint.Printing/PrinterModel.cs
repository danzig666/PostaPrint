using PostaPrint.Core.Calibration;
using PostaPrint.Core.Geometry;
using PostaPrint.Core.Model;

namespace PostaPrint.Printing;

public sealed record PrinterInfo(string Name, string DriverName, string PortName, bool IsNetwork, bool IsDefault, bool IsOffline, string Location)
{
    public override string ToString() => Name;
}

public sealed record MediaSizeOption(string Name, double WidthMm, double HeightMm, string? NativeName = null)
{
    public SizeMm Size => new(WidthMm, HeightMm);
    public override string ToString() => $"{Name} ({WidthMm:0.#} × {HeightMm:0.#} mm)";
}

public sealed record InputBinOption(string Key, string DisplayName)
{
    public override string ToString() => DisplayName;
}

public sealed class PrinterCapabilitiesInfo
{
    public List<MediaSizeOption> MediaSizes { get; } = new();
    public List<InputBinOption> InputBins { get; } = new();
    public List<string> MediaTypes { get; } = new();
    public bool SupportsDuplex { get; set; }
    public bool SupportsColor { get; set; }
    public bool SupportsCustomSize { get; set; }
    public int MaxCopies { get; set; } = 1;
    /// <summary>Nyomtatható terület az alapértelmezett papíron (mm, a lap bal felső sarkától).</summary>
    public RectMm? ImageableArea { get; set; }
    public SizeMm? ImageableAreaPage { get; set; }
    public string? Error { get; set; }
}

/// <summary>Adagolási útmutató egy dokumentumhoz: hova, hogyan kell a papírt behelyezni.</summary>
public sealed class FeedInstruction
{
    public string Tray { get; set; } = "Kézi adagoló";
    /// <summary>Igaz: nyomtatandó oldallal felfelé; hamis: lefelé.</summary>
    public bool PrintSideUp { get; set; }
    public FeedEdge LeadingEdge { get; set; } = FeedEdge.ShortEdge;
    /// <summary>Mi kerül előre / merre néz a dokumentum teteje (szöveges útmutató).</summary>
    public string TopEdgeDirection { get; set; } = "a lap teteje hátrafelé (a nyomtató felé)";
    /// <summary>Borítéknál a fül helyzete.</summary>
    public string Flap { get; set; } = "";
    /// <summary>Tájolás a nyomtatóillesztőben.</summary>
    public string DriverOrientation { get; set; } = "Álló";
    public string Note { get; set; } = "";
    /// <summary>Gyártói forrás (oldalszám), vagy „felhasználói beállítás”.</summary>
    public string Source { get; set; } = "";
    public bool IsEnvelope { get; set; }

    public FeedInstruction Clone() => (FeedInstruction)MemberwiseClone();

    public string Summary() =>
        $"{Tray}: {(PrintSideUp ? "nyomtatandó oldallal FELFELÉ" : "nyomtatandó oldallal LEFELÉ")}, " +
        $"{(LeadingEdge == FeedEdge.LongEdge ? "hosszú éllel" : "rövid éllel")} előre, {TopEdgeDirection}" +
        (string.IsNullOrEmpty(Flap) ? "" : $", fül: {Flap}") + $". Meghajtó: {DriverOrientation} tájolás.";
}

/// <summary>Nyomtatási profil egy dokumentumtípushoz (pl. „Xerox – feladóvevény”).</summary>
public sealed class PrintProfile
{
    public string Name { get; set; } = "";
    public string PrinterName { get; set; } = "";
    /// <summary>A Windows-illesztő tálca-kulcsa (InputBin), üres = automatikus.</summary>
    public string InputBin { get; set; } = "";
    public string TrayDisplayName { get; set; } = "";
    /// <summary>Papírtípus (PageMediaType), pl. „Envelope”, „Plain”, „Label”.</summary>
    public string MediaType { get; set; } = "";
    public bool Duplex { get; set; }
    public bool Color { get; set; }
    public int Copies { get; set; } = 1;
    public bool PrePrinted { get; set; }
    /// <summary>A fizikai lap elforgatása a logikai dokumentumhoz képest.</summary>
    public int RotationDeg { get; set; }
    public FeedInstruction Feed { get; set; } = new();
    public DocumentKind? ForDocument { get; set; }
    /// <summary>A nyomtató konzervatív gyári korlátai (ha ismert): kézi adagoló, borítéktálca.</summary>
    public string HardwarePreset { get; set; } = "";

    public PrintProfile Clone()
    {
        var c = (PrintProfile)MemberwiseClone();
        c.Feed = Feed.Clone();
        return c;
    }

    public override string ToString() => Name;
}

public sealed class PrintJobPage
{
    public required PostaPrint.Rendering.RenderedPage Page { get; init; }
    public PostaPrint.Rendering.RenderLayers Layers { get; init; } = PostaPrint.Rendering.RenderLayers.Print;
}

/// <summary>Egy nyomtatási feladat: azonos papírra és tálcára kerülő oldalak.</summary>
public sealed class PrintJobRequest
{
    public string JobName { get; set; } = "PostaPrint";
    public required PrintProfile Profile { get; init; }
    public required SizeMm LogicalSize { get; init; }
    public List<PrintJobPage> Pages { get; } = new();
    public CalibrationProfile Calibration { get; set; } = CalibrationProfile.None;
    public double BackgroundDpi { get; set; } = 400;
    /// <summary>Előnyomtatott papír: csak a kitöltött adatok; egyébként teljes nyomtatvány háttérrel.</summary>
    public bool PrintBackground { get; set; }
}

public enum PrintOutcome { Submitted, Failed, Cancelled, Simulated }

public sealed class PrintJobResult
{
    public PrintOutcome Outcome { get; init; }
    public string Message { get; init; } = "";
    public List<string> Warnings { get; } = new();
    /// <summary>A meghajtó által ténylegesen elfogadott papírméret (ha lekérdezhető).</summary>
    public SizeMm? AcceptedMediaSize { get; init; }
    public string? OutputFile { get; init; }
    public int? JobId { get; init; }
    public string TicketSnapshot { get; init; } = "";
    public bool Success => Outcome is PrintOutcome.Submitted or PrintOutcome.Simulated;
}

public sealed record QueueJobInfo(int JobId, string Name, string Status, int Pages, DateTime Submitted, string Owner);

/// <summary>Nyomtatási backend absztrakció (Windows, szimulált, később más platform).</summary>
public interface IPrintBackend
{
    string Name { get; }
    IReadOnlyList<PrinterInfo> GetPrinters();
    PrinterCapabilitiesInfo GetCapabilities(string printerName);
    Task<PrintJobResult> PrintAsync(PrintJobRequest request, CancellationToken ct = default);
    IReadOnlyList<QueueJobInfo> GetQueue(string printerName);
    bool CancelJob(string printerName, int jobId);
    void OpenPrinterPreferences(string printerName);
    void OpenQueueWindow(string printerName);
}
