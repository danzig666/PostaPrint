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
    /// <summary>Irányítószám → település azonnali kereséshez (memóriában).</summary>
    public PostalCodeLookup PostalLookup { get; }
    public PostalStreetRepository PostalStreets { get; }
    /// <summary>Utcanév-javaslatok (Posta-utcajegyzék + OpenStreetMap), memóriában.</summary>
    public StreetLookup Streets { get; } = new();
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
        PostalLookup = new PostalCodeLookup(PostalCodes);
        PostalStreets = new PostalStreetRepository(Db);
        Streets.CodesForCity = PostalLookup.CodesFor;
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
        PostaPrint.Core.Model.AddressValidator.PostcodeCityCheck = (code, city) => PostalLookup.Matches(code, city);
        try { PostalLookup.Reload(); }
        catch (Microsoft.Data.Sqlite.SqliteException ex) { App.Log("Irányítószámok betöltése sikertelen: " + ex.Message); }
    }

    public const string BuiltInPostalSource = "Magyar Posta – Iranyitoszam-Internet_uj.xlsx (beépített)";

    /// <summary>A programmal szállított irányítószám-táblázat (a build a posta.hu-ról tölti le).</summary>
    public static string BuiltInPostalCodesFile => Path.Combine(AppContext.BaseDirectory, "BeepitettAdatok", "Iranyitoszamok.xlsx");

    /// <summary>
    /// A beépített irányítószám-táblázat betöltése, ha még nincs adat, vagy a korábban betöltött beépített
    /// változatnál újabb érkezett egy programfrissítéssel. Saját import esetén nem írja felül. Igaz, ha betöltött.
    /// </summary>
    public bool EnsureBuiltInPostalCodes()
    {
        var file = BuiltInPostalCodesFile;
        if (!File.Exists(file)) return false;
        var info = PostalCodes.Info();
        var fileDate = File.GetLastWriteTime(file);
        var needed = info == null || info.Count == 0 ||
                     info.Source == BuiltInPostalSource && (info.SourceDate == null || fileDate > info.SourceDate.Value.AddMinutes(1));
        if (!needed) return false;
        try
        {
            var rows = PostaPrint.Integrations.PostalCodeImporter.Read(file);
            if (rows.Count == 0) return false;
            PostalCodes.Replace(rows, BuiltInPostalSource, fileDate);
            PostalLookup.Reload();
            return true;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or Microsoft.Data.Sqlite.SqliteException or NotSupportedException)
        {
            App.Log("A beépített irányítószám-adatbázis nem tölthető be: " + ex.Message);
            return false;
        }
    }

    /// <summary>Az OpenStreetMapből előállított országos utcalista (ODbL 1.0), a programmal szállítva.</summary>
    public static string BuiltInStreetsFile => Path.Combine(AppContext.BaseDirectory, "BeepitettAdatok", "Utcanevek-OSM.tsv.gz");

    /// <summary>
    /// A Posta utcajegyzékének betöltése az adatbázisba (első indításkor vagy újabb beépített táblázatnál), majd
    /// az utcanév-tár feltöltése. Háttérszálon hívandó.
    /// </summary>
    public void EnsureStreets()
    {
        try
        {
            var file = BuiltInPostalCodesFile;
            if (File.Exists(file))
            {
                var fileDate = File.GetLastWriteTime(file);
                var info = PostalStreets.Info();
                if (info == null || info.Count == 0 || info.SourceDate == null || fileDate > info.SourceDate.Value.AddMinutes(1))
                {
                    var rows = PostaPrint.Integrations.PostalCodeImporter.ReadStreets(file);
                    if (rows.Count > 0) PostalStreets.Replace(rows, fileDate);
                }
            }
            Streets.Load(PostalStreets.All(), BuiltInStreetsFile);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or Microsoft.Data.Sqlite.SqliteException or NotSupportedException)
        {
            App.Log("Az utcanév-jegyzék nem tölthető be: " + ex.Message);
        }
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
