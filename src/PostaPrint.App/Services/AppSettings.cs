using PostaPrint.Core.Text;
using PostaPrint.Rendering;

namespace PostaPrint.App.Services;

public enum AppTheme { System, Light, Dark }

/// <summary>Felhasználói beállítások (az adatbázis settings táblájában, JSON-ként).</summary>
public sealed class AppSettings
{
    public const string Key = "app";

    public AppTheme Theme { get; set; } = AppTheme.System;
    public long? LastSenderId { get; set; }

    // PDF és fájlok
    public string PdfDirectory { get; set; } = "";
    public string LastPdfDirectory { get; set; } = "";
    public string FileNameTemplate { get; set; } = PostaPrint.Core.Text.FileNameTemplate.Default;
    public bool SubfolderBySender { get; set; }
    public bool SubfolderByProject { get; set; }
    public bool SubfolderByDate { get; set; } = true;
    public bool OpenPdfAfterExport { get; set; } = true;

    // Postai jogosultságok – alapértelmezésben kikapcsolva.
    /// <summary>Saját vonalkód nyomtatása (csak a Posta által engedélyezett esetben).</summary>
    public bool BarcodeAllowed { get; set; }
    /// <summary>Kísérleti EFJ XML-export.</summary>
    public bool EfjExportEnabled { get; set; }
    public PostaPrint.Integrations.EfjExporter.EfjHeader EfjHeader { get; set; } = new();

    // Mentés
    public bool AutoBackup { get; set; } = true;
    public int AutoBackupHours { get; set; } = 24;
    public string BackupDirectory { get; set; } = "";
    public string SecondaryBackupDirectory { get; set; } = "";
    public int BackupKeep { get; set; } = 30;

    // Előnézet
    /// <summary>Képernyő-kalibráció az 1:1 nézethez (mért / névleges hossz a monitoron).</summary>
    public double ScreenScale { get; set; } = 1.0;
    public bool ShowGuides { get; set; } = true;
    public bool ShowRulers { get; set; } = true;
    public bool ShowGrid { get; set; }
    public bool ShowBackground { get; set; } = true;

    // Etikett
    public LabelSheetSpec LabelSheet { get; set; } = LabelSheetSpec.Presets[0].Clone();
    public string LabelTemplateId { get; set; } = "builtin-label-70x36";

    // Nyomtatás
    /// <summary>Dokumentumtípus → nyomtatási profil neve.</summary>
    public Dictionary<string, string> ProfileForDocument { get; set; } = new();
    /// <summary>Teljes nyomtatvány (háttérrel) üres papírra – feladóvevény, CN 07.</summary>
    public bool PrintFormsOnBlankPaper { get; set; }
    public bool ConfirmEachPrintJob { get; set; } = true;
    /// <summary>A korábbi belföldi tértivevénylap engedélyezése (csak történeti, alapértelmezésben tiltva).</summary>
    public bool LegacyDomesticCardEnabled { get; set; }

    public AppSettings Clone() =>
        System.Text.Json.JsonSerializer.Deserialize<AppSettings>(System.Text.Json.JsonSerializer.Serialize(this))!;
}
