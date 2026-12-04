using PostaPrint.Data;
using PostaPrint.Integrations;
using PostaPrint.Printing;

namespace PostaPrint.App.Services;

/// <summary>Az alkalmazás szolgáltatásai (egyszerű, kézi függőségkezelés).</summary>
public sealed class AppServices
{
    public AppPaths Paths { get; }
    public Database Db { get; }
    public SenderRepository Senders { get; }
    public RecipientRepository Recipients { get; }
    public ShipmentRepository Shipments { get; }
    public TrackingIdRepository TrackingIds { get; }
    public SettingsStore SettingsStore { get; }
    public CalibrationRepository Calibrations { get; }
    public NamedJsonStore<PrintProfile> PrintProfiles { get; }
    public NamedJsonStore<ImportProfile> ImportProfiles { get; }
    public NamedJsonStore<PostaPrint.Rendering.LabelSheetSpec> LabelSheets { get; }
    public PostalCodeRepository PostalCodes { get; }
    public BackupService Backup { get; }
    public SimulatedPrintBackend SimulatedPrinter { get; }
    public WindowsPrintBackend WindowsPrinter { get; }
    public IPrintBackend Printer { get; }
    public TemplateStore Templates { get; }
    public DocumentService Documents { get; }
    public AppSettings Settings { get; private set; }

    private readonly Dictionary<string, string> _drivers = new(StringComparer.OrdinalIgnoreCase);

    public event EventHandler? SettingsChanged;
    /// <summary>Adatváltozás (feladók, címzettek, küldemények) – a nézetek frissítéséhez.</summary>
    public event EventHandler<string>? DataChanged;

    public AppServices(AppPaths paths)
    {
        Paths = paths;
        paths.EnsureCreated();
        Db = new Database(paths.DatabasePath);
        Db.Migrate();
        Senders = new SenderRepository(Db);
        Recipients = new RecipientRepository(Db);
        Shipments = new ShipmentRepository(Db);
        TrackingIds = new TrackingIdRepository(Db);
        SettingsStore = new SettingsStore(Db);
        Calibrations = new CalibrationRepository(Db);
        PrintProfiles = new NamedJsonStore<PrintProfile>(Db, "print_profiles");
        ImportProfiles = new NamedJsonStore<ImportProfile>(Db, "import_profiles");
        LabelSheets = new NamedJsonStore<PostaPrint.Rendering.LabelSheetSpec>(Db, "label_sheets");
        PostalCodes = new PostalCodeRepository(Db);
        Backup = new BackupService(paths, Db);
        SimulatedPrinter = new SimulatedPrintBackend(paths.SimulatedPrinterDirectory);
        WindowsPrinter = new WindowsPrintBackend();
        Printer = new CompositePrintBackend(WindowsPrinter, SimulatedPrinter);
        Templates = new TemplateStore(paths.TemplatesDirectory);
        Settings = SettingsStore.Get<AppSettings>(AppSettings.Key);
        Templates.Overrides = SettingsStore.Get<Dictionary<string, string>>(TemplateStore.OverridesKey);
        Documents = new DocumentService(this);

        Senders.SeedDefaults();
        // Irányítószám-ellenőrzés, ha van importált adatbázis.
        PostaPrint.Core.Model.AddressValidator.PostcodeCityCheck = (code, city) =>
        {
            try { return PostalCodes.Count() > 0 ? PostalCodes.Matches(code, city) : null; }
            catch (Microsoft.Data.Sqlite.SqliteException) { return null; }
        };
    }

    public void SaveSettings(AppSettings s)
    {
        Settings = s;
        SettingsStore.Set(AppSettings.Key, s);
        SettingsChanged?.Invoke(this, EventArgs.Empty);
    }

    public void SaveSettings() => SaveSettings(Settings);

    public void SaveTemplateOverrides() => SettingsStore.Set(TemplateStore.OverridesKey, Templates.Overrides);

    public void NotifyDataChanged(string what) => DataChanged?.Invoke(this, what);

    public string BackupDirectory => string.IsNullOrWhiteSpace(Settings.BackupDirectory) ? Paths.BackupDirectoryDefault : Settings.BackupDirectory;

    public string PrinterDriver(string printerName)
    {
        lock (_drivers)
        {
            if (_drivers.TryGetValue(printerName, out var d)) return d;
        }
        var info = Printer.GetPrinters().FirstOrDefault(p => p.Name.Equals(printerName, StringComparison.OrdinalIgnoreCase));
        var driver = info?.DriverName ?? "";
        lock (_drivers) _drivers[printerName] = driver;
        return driver;
    }

    /// <summary>Automatikus mentés indításkor, ha esedékes. Hiba esetén csak naplóz.</summary>
    public string? RunAutoBackupIfDue()
    {
        if (!Settings.AutoBackup) return null;
        try
        {
            if (!BackupService.AutoBackupDue(BackupDirectory, TimeSpan.FromHours(Math.Max(1, Settings.AutoBackupHours)))) return null;
            var file = Backup.CreateBackup(BackupDirectory, automatic: true, keep: Settings.BackupKeep);
            if (!string.IsNullOrWhiteSpace(Settings.SecondaryBackupDirectory))
            {
                try
                {
                    Directory.CreateDirectory(Settings.SecondaryBackupDirectory);
                    File.Copy(file, Path.Combine(Settings.SecondaryBackupDirectory, Path.GetFileName(file)), true);
                    BackupService.Prune(Settings.SecondaryBackupDirectory, Settings.BackupKeep);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    App.Log($"Másodlagos (NAS) mentés sikertelen: {ex.Message}");
                }
            }
            return file;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            App.Log($"Automatikus mentés sikertelen: {ex.Message}");
            return null;
        }
    }
}
