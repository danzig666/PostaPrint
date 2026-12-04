using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Win32;

namespace PostaPrint.Setup;

/// <summary>
/// PostaPrint telepítő: felhasználói szintű telepítés (rendszergazdai jog nélkül) a
/// %LOCALAPPDATA%\Programs\PostaPrint mappába, parancsikonokkal és eltávolítási bejegyzéssel (HKCU).
/// Kapcsolók: /S csendes telepítés, /D=&lt;mappa&gt; célmappa, /NODESKTOP, /NOSTARTMENU (csendes módban), /uninstall eltávolítás.
/// A felhasználói adatokat (%APPDATA%\PostaPrint) eltávolításkor csak kifejezett kérésre törli.
/// </summary>
internal static class Program
{
    public const string AppName = "PostaPrint";
    public const string ExeName = "PostaPrint.exe";
    public const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\PostaPrint";
    public static string Version => Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.0";
    public const string ManifestName = "telepitett-fajlok.txt";
    public static string DefaultDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", AppName);

    [STAThread]
    private static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.SetCompatibleTextRenderingDefault(false);
        var silent = args.Any(a => a.Equals("/S", StringComparison.OrdinalIgnoreCase));
        var dir = args.FirstOrDefault(a => a.StartsWith("/D=", StringComparison.OrdinalIgnoreCase))?[3..] ?? DefaultDir;

        try
        {
            if (args.Any(a => a.Equals("/uninstall", StringComparison.OrdinalIgnoreCase)))
                return Uninstall(silent);
            if (silent)
            {
                Install(dir,
                    desktop: !args.Any(a => a.Equals("/NODESKTOP", StringComparison.OrdinalIgnoreCase)),
                    startMenu: !args.Any(a => a.Equals("/NOSTARTMENU", StringComparison.OrdinalIgnoreCase)));
                return 0;
            }
            Application.Run(new InstallForm(dir));
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException)
        {
            if (!silent) MessageBox.Show(ex.Message, $"{AppName} telepítő", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }

    public static Stream? Payload() => Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip");

    public static bool IsRunning() => Process.GetProcessesByName(Path.GetFileNameWithoutExtension(ExeName)).Length > 0;

    public static void Install(string dir, bool desktop, bool startMenu, IProgress<int>? progress = null)
    {
        using var payload = Payload() ?? throw new InvalidOperationException("A telepítőcsomag nem tartalmazza a programot (payload.zip hiányzik). Használja a build.ps1 szkriptet.");
        if (IsRunning()) throw new InvalidOperationException("A PostaPrint fut. Zárja be, majd indítsa újra a telepítést.");
        var full = Path.GetFullPath(dir);
        // Csak üres mappába vagy korábbi telepítés fölé telepítünk: idegen vagy hordozható mappát nem írunk felül
        // (az eltávolítás így sem törölhet a programhoz nem tartozó fájlt).
        if (Directory.Exists(full) && Directory.EnumerateFileSystemEntries(full).Any())
        {
            if (File.Exists(Path.Combine(full, "portable.json")) || Directory.Exists(Path.Combine(full, "Adatok")))
                throw new InvalidOperationException($"A mappa hordozható PostaPrint-példányt tartalmaz, ide nem telepíthető:\n{full}");
            if (!File.Exists(Path.Combine(full, ManifestName)))
                throw new InvalidOperationException($"A mappa nem üres, és nem korábbi PostaPrint-telepítés. Válasszon üres mappát:\n{full}");
        }
        Directory.CreateDirectory(full);
        var written = new List<string>();
        using (var zip = new ZipArchive(payload, ZipArchiveMode.Read))
        {
            var n = 0;
            foreach (var e in zip.Entries)
            {
                var target = Path.GetFullPath(Path.Combine(full, e.FullName));
                if (!target.StartsWith(full + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Érvénytelen útvonal a csomagban.");
                if (e.FullName.EndsWith('/')) { Directory.CreateDirectory(target); continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                e.ExtractToFile(target, overwrite: true);
                written.Add(Path.GetRelativePath(full, target));
                progress?.Report(++n * 100 / Math.Max(1, zip.Entries.Count));
            }
        }
        // A telepítő az eltávolításhoz a program mellé másolódik.
        var self = Environment.ProcessPath!;
        var uninstaller = Path.Combine(full, "PostaPrint-Setup.exe");
        if (!string.Equals(Path.GetFullPath(self), uninstaller, StringComparison.OrdinalIgnoreCase)) File.Copy(self, uninstaller, true);
        written.Add(Path.GetFileName(uninstaller));
        // A korábbi telepítés listájával összefésülve: az eltávolítás csak ezeket törli.
        var manifest = Path.Combine(full, ManifestName);
        var previous = File.Exists(manifest) ? File.ReadAllLines(manifest) : Array.Empty<string>();
        File.WriteAllLines(manifest, previous.Concat(written).Where(l => l.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase));

        var exe = Path.Combine(full, ExeName);
        if (startMenu) CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), $"{AppName}.lnk"), exe, full);
        if (desktop) CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), $"{AppName}.lnk"), exe, full);

        using var key = Registry.CurrentUser.CreateSubKey(UninstallKey);
        key.SetValue("DisplayName", AppName);
        key.SetValue("DisplayVersion", Version);
        key.SetValue("Publisher", AppName);
        key.SetValue("DisplayIcon", exe);
        key.SetValue("InstallLocation", full);
        key.SetValue("UninstallString", $"\"{uninstaller}\" /uninstall");
        key.SetValue("QuietUninstallString", $"\"{uninstaller}\" /uninstall /S");
        key.SetValue("NoModify", 1, RegistryValueKind.DWord);
        key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
        key.SetValue("EstimatedSize", (int)(DirSize(full) / 1024), RegistryValueKind.DWord);
        key.SetValue("InstallDate", DateTime.Today.ToString("yyyyMMdd"));
    }

    private static long DirSize(string dir) => Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length);

    private static void CreateShortcut(string lnk, string target, string workDir)
    {
        var type = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("WScript.Shell nem érhető el.");
        dynamic shell = Activator.CreateInstance(type)!;
        dynamic sc = shell.CreateShortcut(lnk);
        sc.TargetPath = target;
        sc.WorkingDirectory = workDir;
        sc.IconLocation = target + ",0";
        sc.Description = "PostaPrint – postai nyomtatvány- és borítéknyomtató";
        sc.Save();
    }

    private static int Uninstall(bool silent)
    {
        using var key = Registry.CurrentUser.OpenSubKey(UninstallKey);
        var dir = key?.GetValue("InstallLocation") as string ?? Path.GetDirectoryName(Environment.ProcessPath)!;
        var deleteData = false;
        if (!silent)
        {
            if (MessageBox.Show($"Eltávolítja a PostaPrint programot?\n\n{dir}", "PostaPrint eltávolítása", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return 1;
            var data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppName);
            if (Directory.Exists(data))
                deleteData = MessageBox.Show($"A felhasználói adatok (címjegyzék, küldemények, sablonok, mentések) itt találhatók:\n{data}\n\nEzeket is törli? (Alapértelmezés: megmaradnak.)",
                    "Adatok", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }
        if (IsRunning())
        {
            if (!silent) MessageBox.Show("A PostaPrint fut. Zárja be, majd próbálja újra.", "PostaPrint eltávolítása");
            return 1;
        }
        foreach (var lnk in new[]
                 {
                     Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), $"{AppName}.lnk"),
                     Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), $"{AppName}.lnk"),
                 })
            if (File.Exists(lnk)) File.Delete(lnk);
        Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, throwOnMissingSubKey: false);
        if (deleteData)
        {
            var data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppName);
            try { Directory.Delete(data, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        // Csak a telepítő által írt fájlok törlődnek (telepitett-fajlok.txt), majd az üres mappák.
        var full = Path.GetFullPath(dir);
        var manifest = Path.Combine(full, ManifestName);
        var self = Path.GetFullPath(Environment.ProcessPath!);
        if (File.Exists(manifest))
        {
            foreach (var rel in File.ReadAllLines(manifest).Where(l => l.Length > 0))
            {
                var f = Path.GetFullPath(Path.Combine(full, rel));
                if (!f.StartsWith(full + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || string.Equals(f, self, StringComparison.OrdinalIgnoreCase)) continue;
                try { if (File.Exists(f)) File.Delete(f); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
            foreach (var d in Directory.EnumerateDirectories(full, "*", SearchOption.AllDirectories).OrderByDescending(d => d.Length))
                try { if (!Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            File.Delete(manifest);
            // A futó eltávolító önmagát nem törölheti: rövid késleltetés után egy cmd törli, majd a mappát, ha üres.
            Process.Start(new ProcessStartInfo("cmd.exe", $"/c ping 127.0.0.1 -n 3 > nul & del /q \"{self}\" & rmdir \"{full}\"")
            {
                CreateNoWindow = true, UseShellExecute = false, WindowStyle = ProcessWindowStyle.Hidden,
            });
        }
        if (!silent) MessageBox.Show("A PostaPrint eltávolítva.", "PostaPrint eltávolítása");
        return 0;
    }
}

internal sealed class InstallForm : Form
{
    private readonly TextBox _dir = new() { Width = 420 };
    private readonly CheckBox _desktop = new() { Text = "Asztali parancsikon", Checked = true, AutoSize = true };
    private readonly CheckBox _startMenu = new() { Text = "Start menü parancsikon", Checked = true, AutoSize = true };
    private readonly CheckBox _launch = new() { Text = "Indítás a telepítés után", Checked = true, AutoSize = true };
    private readonly ProgressBar _progress = new() { Width = 520, Height = 16 };
    private readonly Button _install = new() { Text = "Telepítés", AutoSize = true };

    public InstallForm(string dir)
    {
        Text = $"PostaPrint {Program.Version} telepítése";
        AutoScaleMode = AutoScaleMode.Dpi;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(16);
        try { Icon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!); } catch (ArgumentException) { }
        _dir.Text = dir;
        var browse = new Button { Text = "Tallózás…", AutoSize = true };
        browse.Click += (_, _) =>
        {
            using var d = new FolderBrowserDialog { SelectedPath = _dir.Text };
            if (d.ShowDialog(this) == DialogResult.OK) _dir.Text = Path.Combine(d.SelectedPath, Program.AppName);
        };
        var cancel = new Button { Text = "Mégse", AutoSize = true, DialogResult = DialogResult.Cancel };
        _install.Click += async (_, _) => await DoInstall();
        var layout = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
        layout.Controls.Add(new Label
        {
            AutoSize = true, MaximumSize = new Size(540, 0),
            Text = "PostaPrint – magyar postai nyomtatvány- és borítéknyomtató.\n\nA program a felhasználó saját mappájába települ, rendszergazdai jog nem szükséges. " +
                   "Az adatok helye: %APPDATA%\\PostaPrint. A program nem küld adatot külső szerverre.\n",
        });
        layout.Controls.Add(new Label { Text = "Telepítési mappa:", AutoSize = true });
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        row.Controls.Add(_dir);
        row.Controls.Add(browse);
        layout.Controls.Add(row);
        layout.Controls.Add(_startMenu);
        layout.Controls.Add(_desktop);
        layout.Controls.Add(_launch);
        layout.Controls.Add(_progress);
        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Width = 540 };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(_install);
        layout.Controls.Add(buttons);
        Controls.Add(layout);
        AcceptButton = _install;
        CancelButton = cancel;
    }

    private async Task DoInstall()
    {
        _install.Enabled = false;
        var dir = _dir.Text.Trim();
        var desktop = _desktop.Checked; var startMenu = _startMenu.Checked;
        var progress = new Progress<int>(p => _progress.Value = Math.Clamp(p, 0, 100));
        try
        {
            await Task.Run(() => Program.Install(dir, desktop, startMenu, progress));
            if (_launch.Checked) Process.Start(new ProcessStartInfo(Path.Combine(dir, Program.ExeName)) { UseShellExecute = true, WorkingDirectory = dir });
            MessageBox.Show(this, "A telepítés befejeződött.", Text);
            Close();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException)
        {
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            _install.Enabled = true;
        }
    }
}
