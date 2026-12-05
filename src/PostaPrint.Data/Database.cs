using Dapper;
using Microsoft.Data.Sqlite;

namespace PostaPrint.Data;

/// <summary>
/// Helyi SQLite-adatbázis verziózott sémamigrációval. Egy gépen, egy felhasználóval használható;
/// hálózati megosztáson nem nyitjuk meg (több gépes irodai módhoz külön szerver szükséges).
/// </summary>
public sealed class Database
{
    public string Path { get; }
    private readonly string _connectionString;

    public Database(string path, bool allowNetworkPath = false)
    {
        Path = System.IO.Path.GetFullPath(path);
        if (!allowNetworkPath && AppPaths.IsNetworkPath(Path))
            throw new NotSupportedException(
                "Az adatbázis nem lehet hálózati megosztáson (SMB/NAS): az SQLite egyidejű hálózati használata adatvesztést okozhat. " +
                "Válasszon helyi adatkönyvtárat; a NAS-ra biztonsági mentést készíthet.");
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = Path,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared,
            Pooling = true,
        }.ToString();
    }

    public SqliteConnection Open()
    {
        var c = new SqliteConnection(_connectionString);
        c.Open();
        c.Execute("PRAGMA foreign_keys = ON; PRAGMA busy_timeout = 5000;");
        return c;
    }

    /// <summary>A program által ismert migrációk. A sorrend és a verziószám nem változhat.</summary>
    public static readonly IReadOnlyList<(int Version, string Description, string Sql)> Migrations = new[]
    {
        (1, "Alapséma", """
            CREATE TABLE IF NOT EXISTS meta(key TEXT PRIMARY KEY, value TEXT);
            CREATE TABLE senders(
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                name TEXT NOT NULL,
                json TEXT NOT NULL,
                updated_at TEXT);
            CREATE TABLE recipients(
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                name TEXT NOT NULL,
                department TEXT NOT NULL DEFAULT '',
                contact TEXT NOT NULL DEFAULT '',
                email TEXT NOT NULL DEFAULT '',
                phone TEXT NOT NULL DEFAULT '',
                category INTEGER NOT NULL DEFAULT 0,
                favorite INTEGER NOT NULL DEFAULT 0,
                last_used TEXT,
                use_count INTEGER NOT NULL DEFAULT 0,
                note TEXT NOT NULL DEFAULT '',
                created_at TEXT,
                updated_at TEXT,
                search_key TEXT NOT NULL DEFAULT '');
            CREATE INDEX ix_recipients_search ON recipients(search_key);
            CREATE TABLE addresses(
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                recipient_id INTEGER NOT NULL REFERENCES recipients(id) ON DELETE CASCADE,
                sort INTEGER NOT NULL DEFAULT 0,
                label TEXT NOT NULL DEFAULT '',
                postal_code TEXT NOT NULL DEFAULT '',
                city TEXT NOT NULL DEFAULT '',
                district TEXT NOT NULL DEFAULT '',
                street_name TEXT NOT NULL DEFAULT '',
                street_type TEXT NOT NULL DEFAULT '',
                house_number TEXT NOT NULL DEFAULT '',
                building TEXT NOT NULL DEFAULT '',
                parcel TEXT NOT NULL DEFAULT '',
                po_box TEXT NOT NULL DEFAULT '',
                country TEXT NOT NULL DEFAULT '',
                foreign_street TEXT NOT NULL DEFAULT '');
            CREATE INDEX ix_addresses_recipient ON addresses(recipient_id);
            CREATE TABLE shipments(
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                internal_id TEXT NOT NULL UNIQUE,
                created_at TEXT NOT NULL,
                updated_at TEXT NOT NULL,
                sender_id INTEGER,
                sender_name TEXT NOT NULL DEFAULT '',
                recipient_id INTEGER,
                recipient_name TEXT NOT NULL DEFAULT '',
                recipient_city TEXT NOT NULL DEFAULT '',
                kind INTEGER NOT NULL,
                services INTEGER NOT NULL,
                envelope TEXT NOT NULL DEFAULT '',
                project TEXT NOT NULL DEFAULT '',
                file_number TEXT NOT NULL DEFAULT '',
                tracking TEXT NOT NULL DEFAULT '',
                status INTEGER NOT NULL,
                posted_at TEXT,
                delivered_at TEXT,
                batch_id TEXT NOT NULL DEFAULT '',
                search_key TEXT NOT NULL DEFAULT '',
                json TEXT NOT NULL);
            CREATE INDEX ix_shipments_created ON shipments(created_at);
            CREATE INDEX ix_shipments_tracking ON shipments(tracking);
            CREATE INDEX ix_shipments_status ON shipments(status);
            CREATE TABLE tracking_ids(
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                number TEXT NOT NULL UNIQUE,
                format TEXT NOT NULL DEFAULT '',
                source TEXT NOT NULL DEFAULT '',
                imported_at TEXT NOT NULL,
                used_by_shipment INTEGER,
                used_at TEXT,
                note TEXT NOT NULL DEFAULT '');
            CREATE TABLE settings(key TEXT PRIMARY KEY, value TEXT NOT NULL);
            CREATE TABLE calibrations(
                key TEXT PRIMARY KEY,
                printer TEXT NOT NULL, driver TEXT NOT NULL, tray TEXT NOT NULL,
                media TEXT NOT NULL, template TEXT NOT NULL, feed TEXT NOT NULL,
                json TEXT NOT NULL, updated_at TEXT NOT NULL);
            CREATE TABLE print_profiles(name TEXT PRIMARY KEY, json TEXT NOT NULL);
            CREATE TABLE import_profiles(name TEXT PRIMARY KEY, json TEXT NOT NULL);
            CREATE TABLE postal_codes(code TEXT NOT NULL, city TEXT NOT NULL, city_key TEXT NOT NULL, part TEXT NOT NULL DEFAULT '');
            CREATE INDEX ix_postal_codes_code ON postal_codes(code);
            CREATE INDEX ix_postal_codes_city ON postal_codes(city_key);
            """),
        (2, "Nyomtatási napló és kézbesítési igazolások", """
            CREATE TABLE print_log(
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                shipment_id INTEGER,
                document TEXT NOT NULL,
                printer TEXT NOT NULL,
                at TEXT NOT NULL,
                outcome TEXT NOT NULL,
                message TEXT NOT NULL DEFAULT '',
                ticket TEXT NOT NULL DEFAULT '');
            CREATE INDEX ix_print_log_shipment ON print_log(shipment_id);
            ALTER TABLE shipments ADD COLUMN proof_path TEXT NOT NULL DEFAULT '';
            """),
        (3, "Etikettív-elrendezések", """
            CREATE TABLE label_sheets(name TEXT PRIMARY KEY, json TEXT NOT NULL);
            """),
        (4, "Utcajegyzék (Magyar Posta, nagyvárosok)", """
            CREATE TABLE postal_streets(code TEXT NOT NULL, city TEXT NOT NULL, name TEXT NOT NULL, type TEXT NOT NULL DEFAULT '');
            CREATE INDEX ix_postal_streets_city ON postal_streets(city);
            """),
    };

    public static int LatestVersion => Migrations.Max(m => m.Version);

    public int GetSchemaVersion()
    {
        using var c = Open();
        c.Execute("CREATE TABLE IF NOT EXISTS meta(key TEXT PRIMARY KEY, value TEXT);");
        var v = c.ExecuteScalar<string?>("SELECT value FROM meta WHERE key='schema_version'");
        return int.TryParse(v, out var n) ? n : 0;
    }

    /// <summary>Migrációk futtatása tranzakcióban. Visszaadja az alkalmazott migrációk számát.</summary>
    public int Migrate(int? targetVersion = null)
    {
        var target = targetVersion ?? LatestVersion;
        var current = GetSchemaVersion();
        if (current > LatestVersion)
            throw new InvalidOperationException($"Az adatbázis újabb programverzióval készült (séma: {current}). Frissítse a programot.");
        var applied = 0;
        using var c = Open();
        foreach (var m in Migrations.Where(m => m.Version > current && m.Version <= target).OrderBy(m => m.Version))
        {
            using var tx = c.BeginTransaction();
            c.Execute(m.Sql, transaction: tx);
            c.Execute("INSERT INTO meta(key, value) VALUES('schema_version', @v) ON CONFLICT(key) DO UPDATE SET value=@v",
                new { v = m.Version.ToString(System.Globalization.CultureInfo.InvariantCulture) }, tx);
            c.Execute("INSERT INTO meta(key, value) VALUES(@k, @d) ON CONFLICT(key) DO UPDATE SET value=@d",
                new { k = $"migration_{m.Version}", d = DateTime.Now.ToString("o") }, tx);
            tx.Commit();
            applied++;
        }
        if (current == 0) c.Execute("PRAGMA journal_mode = WAL;");
        return applied;
    }

    /// <summary>Adatbázis-integritás ellenőrzése.</summary>
    public string IntegrityCheck()
    {
        using var c = Open();
        return c.ExecuteScalar<string>("PRAGMA integrity_check") ?? "?";
    }

    public static void ClearPools() => SqliteConnection.ClearAllPools();
}
