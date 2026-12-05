using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using PostaPrint.App.Services;
using PostaPrint.App.ViewModels;
using PostaPrint.Core.Model;
using PostaPrint.Core.Text;
using PostaPrint.Data;
using PostaPrint.Integrations;

namespace PostaPrint.App.Views;

public sealed class BackupRow(BackupInfo b)
{
    public BackupInfo Info { get; } = b;
    public string FileName => Info.FileName;
    public string SizeText => $"  {Info.SizeBytes / 1024.0 / 1024.0:0.0} MB{(Info.Automatic ? ", automatikus" : "")}";
}

public partial class SettingsPage : UserControl, IPage
{
    private static readonly CultureInfo Hu = CultureInfo.GetCultureInfo("hu-HU");
    private AppSettings _s = new();

    public SettingsPage()
    {
        InitializeComponent();
        ThemeBox.ItemsSource = new[] { new Choice<AppTheme>(AppTheme.System, "Rendszer szerint"), new Choice<AppTheme>(AppTheme.Light, "Világos"), new Choice<AppTheme>(AppTheme.Dark, "Sötét") };
        EfjTvMode.ItemsSource = new[] { new Choice<string>("", "(nincs megadva)") }.Concat(EfjExporter.ReturnReceiptModes.Select(kv => new Choice<string>(kv.Key, $"{kv.Key} – {kv.Value}"))).ToList();
        Loaded += (_, _) => UpdateScreenBar();
    }

    void IPage.OnShown() => Load();
    bool IPage.Save() { Save_Click(this, new RoutedEventArgs()); return true; }

    private void Load()
    {
        _s = App.Services.Settings.Clone();
        ThemeBox.SelectedValue = _s.Theme;
        PdfDir.Text = _s.PdfDirectory;
        SubSender.IsChecked = _s.SubfolderBySender; SubProject.IsChecked = _s.SubfolderByProject; SubDate.IsChecked = _s.SubfolderByDate;
        NameTemplate.Text = _s.FileNameTemplate;
        FormsBlank.IsChecked = _s.PrintFormsOnBlankPaper;
        BarcodeAllowed.IsChecked = _s.BarcodeAllowed;
        EfjEnabled.IsChecked = _s.EfjExportEnabled;
        var h = _s.EfjHeader;
        EfjCustomer.Text = h.CustomerCode; EfjContract.Text = h.ContractCode; EfjName.Text = h.SenderName;
        EfjZip.Text = h.SenderPostalCode; EfjCity.Text = h.SenderCity; EfjAddress.Text = h.SenderAddress; EfjTvMode.SelectedValue = h.ReturnReceiptMode;
        AutoBackup.IsChecked = _s.AutoBackup; BackupHours.Text = _s.AutoBackupHours.ToString(); BackupKeep.Text = _s.BackupKeep.ToString();
        BackupDir.Text = _s.BackupDirectory; NasDir.Text = _s.SecondaryBackupDirectory;
        var p = App.Services.Paths;
        DataDirText.Text = $"{(p.IsPortable ? "Hordozható mód" : "Telepített mód")}: {p.DataDirectory}\nAdatbázis-séma: {App.Services.Db.GetSchemaVersion()}. Címzettek: {App.Services.Recipients.Count()}.";
        var info = App.Services.PostalCodes.Info();
        PostalInfo.Text = info == null ? "Nincs betöltve – az első indításkor a program a beépített Magyar Posta-jegyzéket tölti be." :
            $"{info.Count} sor, forrás: {info.Source}, forrás dátuma: {info.SourceDate:yyyy.MM.dd}, importálva: {info.ImportedAt:yyyy.MM.dd}";
        AboutText.Text = $"PostaPrint {typeof(App).Assembly.GetName().Version?.ToString(3)} – magyar postai nyomtatvány- és borítéknyomtató.\n" +
                         $".NET {Environment.Version}, {(Environment.Is64BitProcess ? "64" : "32")} bites. MIT licenc – https://github.com/danzig666/PostaPrint\n" +
                         "Független, nem hivatalos program: nem áll kapcsolatban a Magyar Posta Zrt.-vel vagy a Xerox Corporationnel, és azok nem támogatják. " +
                         "A „Magyar Posta”, „ePostakönyv”, „Xerox” és „VersaLink” a tulajdonosaik védjegyei; a program csak a kompatibilitás leírására használja őket. " +
                         "A harmadik féltől származó komponensek licencei: THIRD-PARTY-NOTICES.txt. " +
                         "Utcanév-adatok: © OpenStreetMap-közreműködők, ODbL 1.0 (https://www.openstreetmap.org/copyright).";
        ScreenScaleText.Text = $"Jelenlegi szorzó: {_s.ScreenScale:0.0000}";
        UpdateScreenBar();
        LoadBackups();
        StatusText.Text = "";
    }

    private void UpdateScreenBar() => ScreenBar.Width = 100 / 25.4 * 96 * (_s.ScreenScale <= 0 ? 1 : _s.ScreenScale);

    private void LoadBackups() => BackupList.ItemsSource = BackupService.ListBackups(App.Services.BackupDirectory).Select(b => new BackupRow(b)).ToList();

    private static int Int(TextBox t, int def, int min, int max) => int.TryParse(t.Text.Trim(), out var v) ? Math.Clamp(v, min, max) : def;

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var oldTheme = App.Services.Settings.Theme;
        _s.Theme = ThemeBox.SelectedValue is AppTheme t ? t : AppTheme.System;
        _s.PdfDirectory = PdfDir.Text.Trim();
        _s.SubfolderBySender = SubSender.IsChecked == true; _s.SubfolderByProject = SubProject.IsChecked == true; _s.SubfolderByDate = SubDate.IsChecked == true;
        _s.FileNameTemplate = NameTemplate.Text.Trim().Length == 0 ? FileNameTemplate.Default : NameTemplate.Text.Trim();
        _s.PrintFormsOnBlankPaper = FormsBlank.IsChecked == true;
        if (BarcodeAllowed.IsChecked == true && !App.Services.Settings.BarcodeAllowed &&
            MessageBox.Show(Window.GetWindow(this), "Saját vonalkódot csak a Magyar Posta engedélyével, az általa előírt minőségben szabad nyomtatni.\n\nRendelkezik ilyen engedéllyel?",
                "Vonalkód", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            BarcodeAllowed.IsChecked = false;
        _s.BarcodeAllowed = BarcodeAllowed.IsChecked == true;
        _s.EfjExportEnabled = EfjEnabled.IsChecked == true;
        _s.EfjHeader = new EfjExporter.EfjHeader
        {
            CustomerCode = EfjCustomer.Text.Trim(), ContractCode = EfjContract.Text.Trim(), SenderName = EfjName.Text.Trim(),
            SenderPostalCode = EfjZip.Text.Trim(), SenderCity = EfjCity.Text.Trim(), SenderAddress = EfjAddress.Text.Trim(),
            ReturnReceiptMode = EfjTvMode.SelectedValue as string ?? "",
        };
        _s.AutoBackup = AutoBackup.IsChecked == true;
        _s.AutoBackupHours = Int(BackupHours, 24, 1, 24 * 30);
        _s.BackupKeep = Int(BackupKeep, 30, 1, 1000);
        var dir = BackupDir.Text.Trim();
        if (dir.Length > 0 && AppPaths.IsNetworkPath(dir))
            StatusText.Text = "Megjegyzés: a mentési könyvtár hálózati – ez mentéshez megfelelő.";
        _s.BackupDirectory = dir;
        _s.SecondaryBackupDirectory = NasDir.Text.Trim();
        App.Services.SaveSettings(_s.Clone());
        if (oldTheme != _s.Theme) App.ApplyTheme(_s.Theme);
        StatusText.Text = $"Mentve ({DateTime.Now:HH:mm}).";
        LoadBackups();
    }

    private void NameTemplate_TextChanged(object sender, TextChangedEventArgs e)
    {
        NameExample.Text = "Példa: " + FileNameTemplate.Build(NameTemplate.Text, new Dictionary<string, string?>
        {
            ["datum"] = DateTime.Today.ToString("yyyy-MM-dd"), ["ido"] = DateTime.Now.ToString("HHmm"), ["felado"] = "KőszeghyArt Bt.",
            ["cimzett"] = "Mintaváros Önkormányzat", ["telepules"] = "Mintaváros", ["dokumentum"] = "Boritek", ["meret"] = "C5",
            ["projekt"] = "Rendezési terv", ["iktatoszam"] = "123/2026", ["azonosito"] = "", ["belso"] = "PP-2026-000001",
        });
    }

    private void ScreenScale_Click(object sender, RoutedEventArgs e)
    {
        if (!double.TryParse(ScreenMeasured.Text.Replace('.', ','), NumberStyles.Float, Hu, out var measured) || measured < 50 || measured > 200)
        {
            ScreenScaleText.Text = "Adjon meg 50 és 200 mm közötti mért értéket.";
            return;
        }
        _s.ScreenScale = Math.Round((_s.ScreenScale <= 0 ? 1 : _s.ScreenScale) * 100 / measured, 4);
        App.Services.Settings.ScreenScale = _s.ScreenScale;
        App.Services.SaveSettings();
        ScreenScaleText.Text = $"Új szorzó: {_s.ScreenScale:0.0000}. Mérje meg újra a sávot.";
        UpdateScreenBar();
    }

    private void ScreenReset_Click(object sender, RoutedEventArgs e)
    {
        _s.ScreenScale = 1;
        App.Services.Settings.ScreenScale = 1;
        App.Services.SaveSettings();
        ScreenScaleText.Text = "Szorzó: 1,0000";
        UpdateScreenBar();
    }

    private string? BrowseFolder(string current)
    {
        var dlg = new OpenFolderDialog { InitialDirectory = Directory.Exists(current) ? current : App.Services.Paths.DataDirectory };
        return dlg.ShowDialog(Window.GetWindow(this)) == true ? dlg.FolderName : null;
    }

    private void BrowsePdf_Click(object sender, RoutedEventArgs e) { if (BrowseFolder(PdfDir.Text) is { } f) PdfDir.Text = f; }
    private void BrowseBackup_Click(object sender, RoutedEventArgs e) { if (BrowseFolder(BackupDir.Text) is { } f) BackupDir.Text = f; }
    private void BrowseNas_Click(object sender, RoutedEventArgs e) { if (BrowseFolder(NasDir.Text) is { } f) NasDir.Text = f; }

    private void EfjFromSender_Click(object sender, RoutedEventArgs e)
    {
        var senders = App.Services.Senders.GetAll();
        var s = senders.FirstOrDefault(x => x.Id == App.Services.Settings.LastSenderId) ?? senders.FirstOrDefault();
        if (s == null) return;
        EfjName.Text = s.Name;
        EfjZip.Text = s.MailingAddress.PostalCode;
        EfjCity.Text = s.MailingAddress.City;
        EfjAddress.Text = s.MailingAddress.PoBox.Length > 0 ? AddressFormatter.PoBoxLine(s.MailingAddress.PoBox) : AddressFormatter.StreetLine(s.MailingAddress);
    }

    private async void BackupNow_Click(object sender, RoutedEventArgs e)
    {
        StatusText.Text = "Mentés folyamatban…";
        var dir = BackupDir.Text.Trim().Length > 0 ? BackupDir.Text.Trim() : App.Services.Paths.BackupDirectoryDefault;
        var nas = NasDir.Text.Trim();
        var keep = Int(BackupKeep, 30, 1, 1000);
        try
        {
            var file = await Task.Run(() =>
            {
                var f = App.Services.Backup.CreateBackup(dir, automatic: false, keep: keep);
                if (nas.Length > 0)
                {
                    Directory.CreateDirectory(nas);
                    File.Copy(f, Path.Combine(nas, Path.GetFileName(f)), true);
                }
                return f;
            });
            StatusText.Text = $"Mentve: {file}" + (nas.Length > 0 ? " (és a másodlagos helyre)" : "");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            StatusText.Text = "Mentési hiba: " + ex.Message;
        }
        LoadBackups();
    }

    private void Restore_Click(object sender, RoutedEventArgs e)
    {
        if (BackupList.SelectedItem is BackupRow b) DoRestore(b.Info.Path);
    }

    private void RestoreFile_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = "PostaPrint-mentés (*.zip)|*.zip" };
        if (dlg.ShowDialog(Window.GetWindow(this)) == true) DoRestore(dlg.FileName);
    }

    private void DoRestore(string zip)
    {
        if (MessageBox.Show(Window.GetWindow(this), $"Visszaállítja ezt a mentést?\n\n{Path.GetFileName(zip)}\n\nA jelenlegi állapotról előbb biztonsági mentés készül. A visszaállítás után a program újraindul.",
                "Visszaállítás", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        try
        {
            var safety = App.Services.Backup.Restore(zip, App.Services.BackupDirectory);
            MessageBox.Show(Window.GetWindow(this), $"A visszaállítás kész. A korábbi állapot mentése: {Path.GetFileName(safety)}\n\nA program most újraindul.", "Visszaállítás");
            var exe = Environment.ProcessPath;
            if (exe != null)
            {
                // Ugyanazokkal a parancssori argumentumokkal (pl. --data) indul újra.
                var psi = new System.Diagnostics.ProcessStartInfo(exe) { UseShellExecute = false };
                foreach (var a in Environment.GetCommandLineArgs().Skip(1)) psi.ArgumentList.Add(a);
                System.Diagnostics.Process.Start(psi);
            }
            Application.Current.Shutdown();
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            MessageBox.Show(Window.GetWindow(this), "A visszaállítás nem sikerült; az adatok nem változtak.\n\n" + ex.Message, "Visszaállítás", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OpenData_Click(object sender, RoutedEventArgs e) => ShipmentPage.OpenUrl(App.Services.Paths.DataDirectory);
    private void OpenLog_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(App.Services.Paths.LogDirectory);
        ShipmentPage.OpenUrl(App.Services.Paths.LogDirectory);
    }

    private void ImportPostal_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = "Táblázat (*.xlsx;*.csv)|*.xlsx;*.xlsm;*.csv;*.txt" };
        if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
        try
        {
            var rows = PostalCodeImporter.Read(dlg.FileName);
            if (rows.Count == 0) { MessageBox.Show(Window.GetWindow(this), "A fájlban nem található 4 jegyű irányítószám."); return; }
            var dateText = InputBox.Ask(Window.GetWindow(this)!, "A forrás (a táblázat) dátuma (éééé.hh.nn), ha ismert:", "Irányítószám-adatbázis", File.GetLastWriteTime(dlg.FileName).ToString("yyyy.MM.dd"));
            DateTime? date = DateTime.TryParseExact(dateText?.Trim().TrimEnd('.'), "yyyy.MM.dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
            App.Services.PostalCodes.Replace(rows, Path.GetFileName(dlg.FileName), date);
            App.Services.PostalLookup.Reload();
            Load();
            StatusText.Text = $"{rows.Count} irányítószám-sor importálva.";
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or NotSupportedException)
        {
            MessageBox.Show(Window.GetWindow(this), ex.Message);
        }
    }

    private async void BuiltInPostal_Click(object sender, RoutedEventArgs e)
    {
        var file = AppServices.BuiltInPostalCodesFile;
        if (!File.Exists(file)) { MessageBox.Show(Window.GetWindow(this), "A programmal szállított irányítószám-táblázat nem található (internet nélkül fordított program)."); return; }
        StatusText.Text = "Irányítószámok betöltése…";
        try
        {
            var rows = await Task.Run(() => PostalCodeImporter.Read(file));
            App.Services.PostalCodes.Replace(rows, AppServices.BuiltInPostalSource, File.GetLastWriteTime(file));
            App.Services.PostalLookup.Reload();
            Load();
            StatusText.Text = $"{rows.Count} irányítószám-sor betöltve (Magyar Posta, beépített).";
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or NotSupportedException)
        {
            StatusText.Text = "Hiba: " + ex.Message;
        }
    }

    private void PostalWeb_Click(object sender, RoutedEventArgs e) => ShipmentPage.OpenUrl(PostaLinks.PostalCodes);

    private void ExportAll_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Célkönyvtár az exporthoz" };
        if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
        var stamp = DateTime.Now.ToString("yyyy-MM-dd_HHmm");
        RecipientImporter.Export(Path.Combine(dlg.FolderName, $"postaprint_cimjegyzek_{stamp}.xlsx"), App.Services.Recipients.GetAll());
        PostingListExporter.Export(Path.Combine(dlg.FolderName, $"postaprint_kuldemenyek_{stamp}.xlsx"), App.Services.Shipments.Search(new ShipmentQuery { Limit = int.MaxValue }));
        var senders = App.Services.Senders.GetAll();
        XlsxIo.Write(Path.Combine(dlg.FolderName, $"postaprint_feladok_{stamp}.xlsx"), "Feladók",
            new[] { "Név", "Székhely", "Levelezési cím", "Kapcsolattartó", "Telefon", "E-mail", "Igazolás e-mail" },
            senders.Select(s => (IReadOnlyList<string>)new[] { s.Name, s.Seat, s.MailingAddress.OneLine(), s.ContactName, s.Phone, s.Email, s.ProofEmail }));
        StatusText.Text = $"Exportálva: {dlg.FolderName}";
    }

    private void DeleteAll_Click(object sender, RoutedEventArgs e)
    {
        var answer = InputBox.Ask(Window.GetWindow(this)!, "Minden adat (címjegyzék, küldemények, feladók, beállítások, sablonok, kézbesítési igazolások) törlődik. Előtte automatikusan mentés készül.\n\nA megerősítéshez írja be: TÖRLÉS", "Minden adat törlése");
        if (answer?.Trim() != "TÖRLÉS") return;
        try
        {
            var backup = App.Services.Backup.CreateBackup(App.Services.BackupDirectory, automatic: false, keep: 0);
            using (var c = App.Services.Db.Open())
            {
                foreach (var table in new[] { "addresses", "recipients", "shipments", "tracking_ids", "senders", "settings", "calibrations", "print_profiles", "import_profiles", "postal_codes", "print_log", "label_sheets" })
                    Dapper.SqlMapper.Execute(c, $"DELETE FROM {table}");
            }
            foreach (var dir in new[] { App.Services.Paths.TemplatesDirectory, App.Services.Paths.AssetsDirectory, App.Services.Paths.ProofsDirectory })
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            MessageBox.Show(Window.GetWindow(this), $"Az adatok törölve. Mentés a törlés előtti állapotról:\n{backup}\n\nA program most kilép.", "Törlés");
            Application.Current.Shutdown();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
        {
            MessageBox.Show(Window.GetWindow(this), ex.Message);
        }
    }

    private void Doc_Click(object sender, RoutedEventArgs e)
    {
        var name = (string)((Button)sender).Tag;
        var path = Path.Combine(AppContext.BaseDirectory, "Dokumentacio", name);
        if (File.Exists(path)) ShipmentPage.OpenFile(path);
        else MessageBox.Show(Window.GetWindow(this), $"A dokumentum nem található: {path}");
    }
}
