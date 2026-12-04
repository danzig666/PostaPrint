using System.Text.Json;

namespace PostaPrint.Data;

/// <summary>
/// Adatkönyvtár feloldása. Telepített módban: %APPDATA%\PostaPrint. Hordozható módban: ha a program
/// mellett van „portable.json”, az abban megadott (vagy a program melletti „Adatok”) könyvtár.
/// </summary>
public sealed class AppPaths
{
    public string DataDirectory { get; }
    public bool IsPortable { get; }
    public string DatabasePath => Path.Combine(DataDirectory, "postaprint.db");
    public string TemplatesDirectory => Path.Combine(DataDirectory, "Sablonok");
    public string OfficialFormsDirectory => Path.Combine(DataDirectory, "HivatalosNyomtatvanyok");
    public string AssetsDirectory => Path.Combine(DataDirectory, "Kepek");
    public string BackupDirectoryDefault => Path.Combine(DataDirectory, "Mentesek");
    public string DocumentsDirectoryDefault => Path.Combine(DataDirectory, "Dokumentumok");
    public string SimulatedPrinterDirectory => Path.Combine(DataDirectory, "SzimulaltNyomtato");
    public string ProofsDirectory => Path.Combine(DataDirectory, "KezbesitesiIgazolasok");
    public string LogDirectory => Path.Combine(DataDirectory, "Naplo");

    public AppPaths(string dataDirectory, bool portable)
    {
        DataDirectory = Path.GetFullPath(dataDirectory);
        IsPortable = portable;
    }

    public void EnsureCreated()
    {
        foreach (var d in new[] { DataDirectory, TemplatesDirectory, OfficialFormsDirectory, AssetsDirectory, LogDirectory })
            Directory.CreateDirectory(d);
    }

    public sealed class PortableConfig
    {
        public string DataDirectory { get; set; } = "Adatok";
    }

    public static AppPaths Resolve(string? overrideDirectory = null)
    {
        if (!string.IsNullOrWhiteSpace(overrideDirectory)) return new AppPaths(overrideDirectory, true);
        var exeDir = AppContext.BaseDirectory;
        var portableFile = Path.Combine(exeDir, "portable.json");
        if (File.Exists(portableFile))
        {
            var cfg = TryRead(portableFile) ?? new PortableConfig();
            var dir = string.IsNullOrWhiteSpace(cfg.DataDirectory) ? "Adatok" : Environment.ExpandEnvironmentVariables(cfg.DataDirectory);
            if (!Path.IsPathRooted(dir)) dir = Path.Combine(exeDir, dir);
            return new AppPaths(dir, true);
        }
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return new AppPaths(Path.Combine(appData, "PostaPrint"), false);
    }

    private static PortableConfig? TryRead(string path)
    {
        try { return JsonSerializer.Deserialize<PortableConfig>(File.ReadAllText(path)); }
        catch (Exception ex) when (ex is JsonException or IOException) { return null; }
    }

    /// <summary>Hordozható módban az adatkönyvtár áthelyezése (a portable.json frissítésével).</summary>
    public static void SetPortableDataDirectory(string directory)
    {
        var portableFile = Path.Combine(AppContext.BaseDirectory, "portable.json");
        File.WriteAllText(portableFile, JsonSerializer.Serialize(new PortableConfig { DataDirectory = directory }, new JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>Hálózati útvonal-e (UNC vagy hálózati meghajtó). SQLite-ot nem nyitunk meg SMB-megosztáson.</summary>
    public static bool IsNetworkPath(string path)
    {
        var full = Path.GetFullPath(path);
        if (full.StartsWith(@"\\", StringComparison.Ordinal)) return true;
        try
        {
            var root = Path.GetPathRoot(full);
            if (string.IsNullOrEmpty(root)) return false;
            return new DriveInfo(root).DriveType == DriveType.Network;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
