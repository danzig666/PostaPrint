using System.Globalization;
using System.IO.Compression;
using Microsoft.Data.Sqlite;

namespace PostaPrint.Data;

public sealed record BackupInfo(string Path, DateTime CreatedAt, long SizeBytes, bool Automatic)
{
    public string FileName => System.IO.Path.GetFileName(Path);
}

/// <summary>
/// Biztonsági mentés: ZIP, benne az adatbázis konzisztens pillanatképe (SQLite online backup),
/// a sablonok, képek és letöltött nyomtatványok. Verziózott: a legújabb N mentés marad meg.
/// A célkönyvtár lehet helyi, hálózati meghajtó vagy UNC-útvonal (NAS).
/// </summary>
public sealed class BackupService(AppPaths paths, Database db)
{
    public const string Prefix = "postaprint-mentes-";

    public string CreateBackup(string targetDirectory, bool automatic = false, int keep = 30)
    {
        Directory.CreateDirectory(targetDirectory);
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var name = $"{Prefix}{stamp}{(automatic ? "-auto" : "")}.zip";
        var target = Path.Combine(targetDirectory, name);
        // Azonos másodpercben készült mentés (pl. visszaállítás előtti biztonsági mentés) ne írja felül a másikat.
        for (var i = 2; File.Exists(target); i++)
            target = Path.Combine(targetDirectory, $"{Prefix}{stamp}-{i}{(automatic ? "-auto" : "")}.zip");
        var tmpDb = Path.Combine(Path.GetTempPath(), $"postaprint-backup-{Guid.NewGuid():N}.db");
        try
        {
            using (var src = db.Open())
            using (var dst = new SqliteConnection($"Data Source={tmpDb};Pooling=False"))
            {
                dst.Open();
                src.BackupDatabase(dst);
            }
            SqliteConnection.ClearAllPools();
            var tmpZip = target + ".tmp";
            if (File.Exists(tmpZip)) File.Delete(tmpZip);
            using (var zip = ZipFile.Open(tmpZip, ZipArchiveMode.Create))
            {
                zip.CreateEntryFromFile(tmpDb, "postaprint.db", CompressionLevel.Optimal);
                AddDirectory(zip, paths.TemplatesDirectory, "Sablonok");
                AddDirectory(zip, paths.AssetsDirectory, "Kepek");
                AddDirectory(zip, paths.OfficialFormsDirectory, "HivatalosNyomtatvanyok");
                AddDirectory(zip, paths.ProofsDirectory, "KezbesitesiIgazolasok");
                var info = zip.CreateEntry("mentes-info.txt");
                using var w = new StreamWriter(info.Open());
                w.WriteLine($"PostaPrint biztonsági mentés");
                w.WriteLine($"Létrehozva: {DateTime.Now:yyyy.MM.dd HH:mm:ss}");
                w.WriteLine($"Adatbázis-séma: {db.GetSchemaVersion()}");
                w.WriteLine($"Automatikus: {(automatic ? "igen" : "nem")}");
            }
            File.Move(tmpZip, target, true);
        }
        finally
        {
            TryDelete(tmpDb);
        }
        Prune(targetDirectory, keep);
        return target;
    }

    private static void AddDirectory(ZipArchive zip, string dir, string entryRoot)
    {
        if (!Directory.Exists(dir)) return;
        foreach (var f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(dir, f).Replace('\\', '/');
            zip.CreateEntryFromFile(f, $"{entryRoot}/{rel}", CompressionLevel.Optimal);
        }
    }

    public static List<BackupInfo> ListBackups(string directory)
    {
        if (!Directory.Exists(directory)) return new List<BackupInfo>();
        return Directory.EnumerateFiles(directory, Prefix + "*.zip")
            .Select(f => new FileInfo(f))
            .Select(fi => new BackupInfo(fi.FullName, fi.LastWriteTime, fi.Length, fi.Name.Contains("-auto", StringComparison.Ordinal)))
            .OrderByDescending(b => b.CreatedAt)
            .ToList();
    }

    public static void Prune(string directory, int keep)
    {
        if (keep <= 0) return;
        foreach (var b in ListBackups(directory).Skip(keep)) TryDelete(b.Path);
    }

    /// <summary>Szükséges-e automatikus mentés (naponta egyszer).</summary>
    public static bool AutoBackupDue(string directory, TimeSpan interval) =>
        ListBackups(directory).FirstOrDefault() is not { } last || DateTime.Now - last.CreatedAt >= interval;

    /// <summary>
    /// Visszaállítás. A jelenlegi állapotról előbb mentés készül; az adatbázist csak érvényes,
    /// PostaPrint-sémájú fájlra cseréli. A hívónak utána újra kell indítania az alkalmazást.
    /// </summary>
    public string Restore(string backupZip, string safetyBackupDirectory)
    {
        var safety = CreateBackup(safetyBackupDirectory, automatic: false, keep: 0);
        var tmp = Path.Combine(Path.GetTempPath(), $"postaprint-restore-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmp);
        try
        {
            ZipFile.ExtractToDirectory(backupZip, tmp);
            var dbFile = Path.Combine(tmp, "postaprint.db");
            if (!File.Exists(dbFile)) throw new InvalidDataException("A mentésben nincs adatbázis.");
            var check = new Database(dbFile, allowNetworkPath: true);
            var v = check.GetSchemaVersion();
            if (v < 1) throw new InvalidDataException("A mentés nem PostaPrint-adatbázist tartalmaz.");
            if (v > Database.LatestVersion) throw new InvalidDataException("A mentés újabb programverzióval készült.");
            if (check.IntegrityCheck() != "ok") throw new InvalidDataException("A mentett adatbázis sérült.");
            SqliteConnection.ClearAllPools();

            // Az élő adatbázis tartalmát az SQLite online backup API-val cseréljük le (WAL-módban is konzisztens,
            // nem kell a fájlt nyitott kapcsolatok mellett felülírni).
            using (var src = check.Open())
            using (var live = db.Open())
                src.BackupDatabase(live);
            SqliteConnection.ClearAllPools();
            ReplaceDirectory(Path.Combine(tmp, "Sablonok"), paths.TemplatesDirectory);
            ReplaceDirectory(Path.Combine(tmp, "Kepek"), paths.AssetsDirectory);
            ReplaceDirectory(Path.Combine(tmp, "HivatalosNyomtatvanyok"), paths.OfficialFormsDirectory);
            ReplaceDirectory(Path.Combine(tmp, "KezbesitesiIgazolasok"), paths.ProofsDirectory);
            db.Migrate();
            return safety;
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(tmp, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private static void ReplaceDirectory(string source, string target)
    {
        if (!Directory.Exists(source)) return;
        if (Directory.Exists(target)) Directory.Delete(target, true);
        foreach (var f in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var dest = Path.Combine(target, Path.GetRelativePath(source, f));
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(f, dest, true);
        }
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
