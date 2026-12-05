using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Dapper;
using Microsoft.Data.Sqlite;
using PostaPrint.Core.Calibration;
using PostaPrint.Core.Model;
using PostaPrint.Core.Text;

namespace PostaPrint.Data;

public static class Json
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
        WriteIndented = false,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All),
    };

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);
    public static T? Deserialize<T>(string? json) => string.IsNullOrWhiteSpace(json) ? default : JsonSerializer.Deserialize<T>(json, Options);
}

internal static class Dt
{
    public static string? ToDb(DateTime? d) => d?.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
    public static DateTime? FromDb(string? s) =>
        DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var d) ? d : null;
}

// ======================================================================= Feladók

public sealed class SenderRepository(Database db)
{
    public List<SenderProfile> GetAll()
    {
        using var c = db.Open();
        return c.Query<(long id, string json)>("SELECT id, json FROM senders ORDER BY name COLLATE NOCASE")
            .Select(r =>
            {
                var s = Json.Deserialize<SenderProfile>(r.json) ?? new SenderProfile();
                s.Id = r.id;
                return s;
            }).ToList();
    }

    public SenderProfile? Get(long id) => GetAll().FirstOrDefault(s => s.Id == id);

    public long Save(SenderProfile s)
    {
        s.UpdatedAt = DateTime.Now;
        using var c = db.Open();
        if (s.Id == 0)
        {
            s.Id = c.ExecuteScalar<long>("INSERT INTO senders(name, json, updated_at) VALUES(@n, '{}', @u); SELECT last_insert_rowid();",
                new { n = s.Name, u = Dt.ToDb(s.UpdatedAt) });
        }
        c.Execute("UPDATE senders SET name=@n, json=@j, updated_at=@u WHERE id=@id",
            new { n = s.Name, j = Json.Serialize(s), u = Dt.ToDb(s.UpdatedAt), id = s.Id });
        return s.Id;
    }

    public void Delete(long id)
    {
        using var c = db.Open();
        c.Execute("DELETE FROM senders WHERE id=@id", new { id });
    }

    /// <summary>Első indításkor a két, üresen konfigurálható céges profil (csak a név van kitöltve).</summary>
    public void SeedDefaults()
    {
        using var c = db.Open();
        if (c.ExecuteScalar<long>("SELECT COUNT(*) FROM senders") > 0) return;
        foreach (var name in new[] { "KőszeghyArt Bt.", "T 4 Terv Bt." })
            Save(new SenderProfile { Name = name });
    }
}

// ======================================================================= Címjegyzék

public sealed class RecipientQuery
{
    public string Text { get; set; } = "";
    public RecipientCategory? Category { get; set; }
    public bool FavoritesOnly { get; set; }
    public bool RecentFirst { get; set; }
    public int Limit { get; set; } = 500;
}

public sealed class RecipientRepository(Database db)
{
    private sealed class Row
    {
        public long id { get; set; }
        public string name { get; set; } = "";
        public string department { get; set; } = "";
        public string contact { get; set; } = "";
        public string email { get; set; } = "";
        public string phone { get; set; } = "";
        public long category { get; set; }
        public long favorite { get; set; }
        public string? last_used { get; set; }
        public long use_count { get; set; }
        public string note { get; set; } = "";
        public string? created_at { get; set; }
        public string? updated_at { get; set; }
    }

    private sealed class AddrRow
    {
        public long id { get; set; }
        public long recipient_id { get; set; }
        public string label { get; set; } = "";
        public string postal_code { get; set; } = "";
        public string city { get; set; } = "";
        public string district { get; set; } = "";
        public string street_name { get; set; } = "";
        public string street_type { get; set; } = "";
        public string house_number { get; set; } = "";
        public string building { get; set; } = "";
        public string parcel { get; set; } = "";
        public string po_box { get; set; } = "";
        public string country { get; set; } = "";
        public string foreign_street { get; set; } = "";
    }

    public static string BuildSearchKey(Recipient r) => TextNormalizer.SearchKey(string.Join(" ",
        new[] { r.Name, r.Department, r.ContactName, r.Email, r.Note }
            .Concat(r.Addresses.SelectMany(a => new[] { a.PostalCode, a.City, a.District, a.StreetName, a.StreetType, a.HouseNumber, a.Country, a.Label }))));

    public long Count()
    {
        using var c = db.Open();
        return c.ExecuteScalar<long>("SELECT COUNT(*) FROM recipients");
    }

    public List<Recipient> Search(RecipientQuery q)
    {
        using var c = db.Open();
        var sql = "SELECT * FROM recipients WHERE 1=1";
        var p = new DynamicParameters();
        var words = TextNormalizer.SearchKey(q.Text).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < words.Length; i++)
        {
            sql += $" AND search_key LIKE @w{i}";
            p.Add($"w{i}", "%" + words[i] + "%");
        }
        if (q.Category is { } cat) { sql += " AND category=@cat"; p.Add("cat", (int)cat); }
        if (q.FavoritesOnly) sql += " AND favorite=1";
        sql += q.RecentFirst
            ? " ORDER BY last_used IS NULL, last_used DESC, name COLLATE NOCASE"
            : " ORDER BY favorite DESC, name COLLATE NOCASE";
        sql += " LIMIT @lim";
        p.Add("lim", q.Limit);
        var rows = c.Query<Row>(sql, p).ToList();
        return Materialize(c, rows);
    }

    public Recipient? Get(long id)
    {
        using var c = db.Open();
        var rows = c.Query<Row>("SELECT * FROM recipients WHERE id=@id", new { id }).ToList();
        return Materialize(c, rows).FirstOrDefault();
    }

    public List<Recipient> GetAll()
    {
        using var c = db.Open();
        return Materialize(c, c.Query<Row>("SELECT * FROM recipients ORDER BY name COLLATE NOCASE").ToList());
    }

    private static List<Recipient> Materialize(SqliteConnection c, List<Row> rows)
    {
        if (rows.Count == 0) return new List<Recipient>();
        var ids = rows.Select(r => r.id).ToArray();
        var addrs = new List<AddrRow>();
        foreach (var chunk in ids.Chunk(500))
            addrs.AddRange(c.Query<AddrRow>("SELECT * FROM addresses WHERE recipient_id IN @ids ORDER BY sort, id", new { ids = chunk }));
        var lookup = addrs.ToLookup(a => a.recipient_id);
        return rows.Select(r => new Recipient
        {
            Id = r.id, Name = r.name, Department = r.department, ContactName = r.contact, Email = r.email, Phone = r.phone,
            Category = (RecipientCategory)r.category, IsFavorite = r.favorite != 0, LastUsedAt = Dt.FromDb(r.last_used),
            UseCount = (int)r.use_count, Note = r.note, CreatedAt = Dt.FromDb(r.created_at) ?? DateTime.Now,
            UpdatedAt = Dt.FromDb(r.updated_at) ?? DateTime.Now,
            Addresses = lookup[r.id].Select(a => new PostalAddress
            {
                Id = a.id, Label = a.label, PostalCode = a.postal_code, City = a.city, District = a.district, StreetName = a.street_name,
                StreetType = a.street_type, HouseNumber = a.house_number, BuildingDetail = a.building, ParcelNumber = a.parcel,
                PoBox = a.po_box, Country = a.country, ForeignStreetLine = a.foreign_street,
            }).ToList(),
        }).ToList();
    }

    public long Save(Recipient r) => SaveMany(new[] { r });

    public long SaveMany(IEnumerable<Recipient> items)
    {
        using var c = db.Open();
        using var tx = c.BeginTransaction();
        long last = 0;
        foreach (var r in items)
        {
            r.UpdatedAt = DateTime.Now;
            var args = new
            {
                r.Name, r.Department, contact = r.ContactName, r.Email, r.Phone, category = (int)r.Category,
                favorite = r.IsFavorite ? 1 : 0, last_used = Dt.ToDb(r.LastUsedAt), use_count = r.UseCount, r.Note,
                created_at = Dt.ToDb(r.CreatedAt), updated_at = Dt.ToDb(r.UpdatedAt), search_key = BuildSearchKey(r), r.Id,
            };
            if (r.Id == 0)
            {
                r.Id = c.ExecuteScalar<long>("""
                    INSERT INTO recipients(name, department, contact, email, phone, category, favorite, last_used, use_count, note, created_at, updated_at, search_key)
                    VALUES(@Name, @Department, @contact, @Email, @Phone, @category, @favorite, @last_used, @use_count, @Note, @created_at, @updated_at, @search_key);
                    SELECT last_insert_rowid();
                    """, args, tx);
            }
            else
            {
                c.Execute("""
                    UPDATE recipients SET name=@Name, department=@Department, contact=@contact, email=@Email, phone=@Phone, category=@category,
                    favorite=@favorite, last_used=@last_used, use_count=@use_count, note=@Note, updated_at=@updated_at, search_key=@search_key WHERE id=@Id
                    """, args, tx);
                c.Execute("DELETE FROM addresses WHERE recipient_id=@Id", new { r.Id }, tx);
            }
            var sort = 0;
            foreach (var a in r.Addresses)
            {
                a.Id = c.ExecuteScalar<long>("""
                    INSERT INTO addresses(recipient_id, sort, label, postal_code, city, district, street_name, street_type, house_number, building, parcel, po_box, country, foreign_street)
                    VALUES(@rid, @sort, @Label, @PostalCode, @City, @District, @StreetName, @StreetType, @HouseNumber, @BuildingDetail, @ParcelNumber, @PoBox, @Country, @ForeignStreetLine);
                    SELECT last_insert_rowid();
                    """, new
                {
                    rid = r.Id, sort = sort++, a.Label, a.PostalCode, a.City, a.District, a.StreetName, a.StreetType, a.HouseNumber,
                    a.BuildingDetail, a.ParcelNumber, a.PoBox, a.Country, a.ForeignStreetLine,
                }, tx);
            }
            last = r.Id;
        }
        tx.Commit();
        return last;
    }

    public void Delete(long id)
    {
        using var c = db.Open();
        c.Execute("DELETE FROM recipients WHERE id=@id", new { id });
    }

    public void SetFavorite(long id, bool fav)
    {
        using var c = db.Open();
        c.Execute("UPDATE recipients SET favorite=@f WHERE id=@id", new { f = fav ? 1 : 0, id });
    }

    public void MarkUsed(long id)
    {
        using var c = db.Open();
        c.Execute("UPDATE recipients SET last_used=@d, use_count=use_count+1 WHERE id=@id", new { d = Dt.ToDb(DateTime.Now), id });
    }

    /// <summary>Lehetséges duplikátumok: azonos normalizált név és irányítószám, vagy azonos név és utca.</summary>
    public List<Recipient> FindDuplicates(Recipient r)
    {
        var name = TextNormalizer.SearchKey(r.Name);
        if (name.Length == 0) return new List<Recipient>();
        var a = r.Addresses.FirstOrDefault() ?? new PostalAddress();
        return Search(new RecipientQuery { Text = r.Name, Limit = 50 })
            .Where(x => x.Id != r.Id && TextNormalizer.SearchKey(x.Name) == name)
            .Where(x => x.Addresses.Count == 0 || a.IsEmpty || x.Addresses.Any(y => DuplicateDetector.SameAddress(y, a)))
            .ToList();
    }
}

public static class DuplicateDetector
{
    public static bool SameAddress(PostalAddress a, PostalAddress b) =>
        TextNormalizer.SearchKey(a.PostalCode) == TextNormalizer.SearchKey(b.PostalCode) &&
        TextNormalizer.SearchKey(a.City) == TextNormalizer.SearchKey(b.City) &&
        TextNormalizer.SearchKey(a.StreetName + " " + a.HouseNumber + " " + a.PoBox) == TextNormalizer.SearchKey(b.StreetName + " " + b.HouseNumber + " " + b.PoBox);

    public static string Key(string name, PostalAddress a) =>
        TextNormalizer.SearchKey($"{name}|{a.PostalCode}|{a.City}|{a.StreetName}|{a.HouseNumber}|{a.PoBox}");

    /// <summary>Címzett kulcsa (név + első cím) az ismétlődésvizsgálathoz.</summary>
    public static string KeyOf(Recipient r) => Key($"{r.Name} {r.Department}", r.Addresses.FirstOrDefault() ?? new PostalAddress());

    /// <summary>Csoportosítja a duplikátumgyanús elemeket (azonos kulcs).</summary>
    public static List<List<T>> Groups<T>(IEnumerable<T> items, Func<T, string> key) =>
        items.GroupBy(key).Where(g => g.Count() > 1 && g.Key.Trim('|', ' ').Length > 0).Select(g => g.ToList()).ToList();
}

// ======================================================================= Küldemények

public sealed class ShipmentQuery
{
    public string Text { get; set; } = "";
    public long? SenderId { get; set; }
    public string Project { get; set; } = "";
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
    public ShipmentStatus? Status { get; set; }
    public ShipmentKind? Kind { get; set; }
    public PostalServices? HasService { get; set; }
    public string BatchId { get; set; } = "";
    public int Limit { get; set; } = 1000;
}

public sealed class DuplicateTrackingException(string number, string internalId)
    : Exception($"A(z) {number} küldeményazonosító már használatban van ({internalId}).")
{
    public string Number { get; } = number;
    public string ExistingInternalId { get; } = internalId;
}

public sealed class ShipmentRepository(Database db)
{
    public string NextInternalId(SqliteConnection c, SqliteTransaction tx)
    {
        var year = DateTime.Now.Year;
        var key = $"shipment_seq_{year}";
        var current = c.ExecuteScalar<string?>("SELECT value FROM meta WHERE key=@k", new { k = key }, tx);
        var n = (int.TryParse(current, out var v) ? v : 0) + 1;
        c.Execute("INSERT INTO meta(key, value) VALUES(@k, @v) ON CONFLICT(key) DO UPDATE SET value=@v",
            new { k = key, v = n.ToString(CultureInfo.InvariantCulture) }, tx);
        return $"PP-{year}-{n:000000}";
    }

    private static string SearchKey(Shipment s) => TextNormalizer.SearchKey(string.Join(" ",
        s.InternalId, s.Recipient.Name, s.Recipient.Department, s.Recipient.ContactName, s.Recipient.Address.City,
        s.Recipient.Address.PostalCode, s.ProjectName, s.FileNumber, s.InternalReference, s.TrackingNumber, s.Note, s.Sender.Name));

    /// <summary>Ellenőrzi, hogy a postai azonosítót nem használja-e már egy másik küldemény.</summary>
    public string? FindTrackingOwner(string tracking, long exceptId)
    {
        var n = TrackingNumbers.Normalize(tracking);
        if (n.Length == 0) return null;
        using var c = db.Open();
        return c.ExecuteScalar<string?>("SELECT internal_id FROM shipments WHERE tracking=@t AND id<>@id LIMIT 1", new { t = n, id = exceptId });
    }

    public long Save(Shipment s)
    {
        s.TrackingNumber = TrackingNumbers.Normalize(s.TrackingNumber);
        if (s.TrackingNumber.Length > 0 && FindTrackingOwner(s.TrackingNumber, s.Id) is { } owner)
            throw new DuplicateTrackingException(s.TrackingNumber, owner);
        s.UpdatedAt = DateTime.Now;
        using var c = db.Open();
        using var tx = c.BeginTransaction();
        if (s.Id == 0)
        {
            if (string.IsNullOrEmpty(s.InternalId)) s.InternalId = NextInternalId(c, tx);
            s.Id = c.ExecuteScalar<long>("INSERT INTO shipments(internal_id, created_at, updated_at, kind, services, status, json) VALUES(@i, @c, @u, 0, 0, 0, '{}'); SELECT last_insert_rowid();",
                new { i = s.InternalId, c = Dt.ToDb(s.CreatedAt), u = Dt.ToDb(s.UpdatedAt) }, tx);
        }
        c.Execute("""
            UPDATE shipments SET updated_at=@u, sender_id=@sid, sender_name=@sn, recipient_id=@rid, recipient_name=@rn, recipient_city=@rc,
            kind=@k, services=@sv, envelope=@env, project=@p, file_number=@fn, tracking=@t, status=@st, posted_at=@pa, delivered_at=@da,
            batch_id=@b, search_key=@sk, proof_path=@pp, json=@j WHERE id=@id
            """, new
        {
            u = Dt.ToDb(s.UpdatedAt), sid = s.SenderId, sn = s.Sender.Name, rid = s.Recipient.RecipientId, rn = s.Recipient.Name,
            rc = s.Recipient.Address.City, k = (int)s.Kind, sv = (int)s.Services, env = s.EnvelopeCode, p = s.ProjectName,
            fn = s.FileNumber, t = s.TrackingNumber, st = (int)s.Status, pa = Dt.ToDb(s.PostedAt), da = Dt.ToDb(s.DeliveredAt),
            b = s.BatchId, sk = SearchKey(s), pp = s.ProofOfDeliveryPath, j = Json.Serialize(s), id = s.Id,
        }, tx);
        if (s.TrackingNumber.Length > 0)
            c.Execute("UPDATE tracking_ids SET used_by_shipment=@id, used_at=COALESCE(used_at, @d) WHERE number=@t",
                new { id = s.Id, d = Dt.ToDb(DateTime.Now), t = s.TrackingNumber }, tx);
        tx.Commit();
        return s.Id;
    }

    public Shipment? FindByTracking(string tracking)
    {
        var n = TrackingNumbers.Normalize(tracking);
        if (n.Length == 0) return null;
        using var c = db.Open();
        var id = c.ExecuteScalar<long?>("SELECT id FROM shipments WHERE tracking=@t LIMIT 1", new { t = n });
        return id is long i ? Get(i) : null;
    }

    public Shipment? Get(long id)
    {
        using var c = db.Open();
        var r = c.QueryFirstOrDefault<(long id, string json)>("SELECT id, json FROM shipments WHERE id=@id", new { id });
        return r.json == null ? null : Load(r.id, r.json);
    }

    private static Shipment Load(long id, string json)
    {
        var s = Json.Deserialize<Shipment>(json) ?? new Shipment();
        s.Id = id;
        return s;
    }

    public List<Shipment> Search(ShipmentQuery q)
    {
        using var c = db.Open();
        var sql = "SELECT id, json FROM shipments WHERE 1=1";
        var p = new DynamicParameters();
        var words = TextNormalizer.SearchKey(q.Text).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < words.Length; i++) { sql += $" AND search_key LIKE @w{i}"; p.Add($"w{i}", "%" + words[i] + "%"); }
        if (q.SenderId is { } sid) { sql += " AND sender_id=@sid"; p.Add("sid", sid); }
        if (!string.IsNullOrWhiteSpace(q.Project)) { sql += " AND project LIKE @proj"; p.Add("proj", "%" + q.Project.Trim() + "%"); }
        if (q.From is { } f) { sql += " AND created_at >= @f"; p.Add("f", Dt.ToDb(f.Date)); }
        if (q.To is { } t) { sql += " AND created_at < @t"; p.Add("t", Dt.ToDb(t.Date.AddDays(1))); }
        if (q.Status is { } st) { sql += " AND status=@st"; p.Add("st", (int)st); }
        if (q.Kind is { } k) { sql += " AND kind=@k"; p.Add("k", (int)k); }
        if (q.HasService is { } sv && sv != PostalServices.None) { sql += " AND (services & @sv) = @sv"; p.Add("sv", (int)sv); }
        if (!string.IsNullOrWhiteSpace(q.BatchId)) { sql += " AND batch_id=@b"; p.Add("b", q.BatchId); }
        sql += " ORDER BY created_at DESC, id DESC LIMIT @lim";
        p.Add("lim", q.Limit);
        return c.Query<(long id, string json)>(sql, p).Select(r => Load(r.id, r.json)).ToList();
    }

    public List<string> Projects()
    {
        using var c = db.Open();
        return c.Query<string>("SELECT DISTINCT project FROM shipments WHERE project<>'' ORDER BY project COLLATE NOCASE").ToList();
    }

    public void Delete(long id)
    {
        using var c = db.Open();
        c.Execute("UPDATE tracking_ids SET used_by_shipment=NULL, used_at=NULL WHERE used_by_shipment=@id", new { id });
        c.Execute("DELETE FROM shipments WHERE id=@id", new { id });
    }

    public void LogPrint(long? shipmentId, string document, string printer, string outcome, string message, string ticket = "")
    {
        using var c = db.Open();
        c.Execute("INSERT INTO print_log(shipment_id, document, printer, at, outcome, message, ticket) VALUES(@s, @d, @p, @a, @o, @m, @t)",
            new { s = shipmentId, d = document, p = printer, a = Dt.ToDb(DateTime.Now), o = outcome, m = message, t = ticket });
    }

    public List<(DateTime At, string Document, string Printer, string Outcome, string Message)> PrintLog(long shipmentId)
    {
        using var c = db.Open();
        return c.Query<(string at, string document, string printer, string outcome, string message)>(
                "SELECT at, document, printer, outcome, message FROM print_log WHERE shipment_id=@id ORDER BY id DESC", new { id = shipmentId })
            .Select(r => (Dt.FromDb(r.at) ?? DateTime.MinValue, r.document, r.printer, r.outcome, r.message)).ToList();
    }
}

// ======================================================================= Postai azonosítók

public sealed record TrackingIdEntry(long Id, string Number, string Format, string Source, DateTime ImportedAt, long? UsedByShipment, DateTime? UsedAt, string Note)
{
    public bool IsUsed => UsedByShipment != null || UsedAt != null;
}

public sealed record TrackingImportResult(int Added, int Duplicates, int Invalid, IReadOnlyList<string> Messages);

/// <summary>A Magyar Postától kapott (importált) azonosítók nyilvántartása. Azonosítót nem generál.</summary>
public sealed class TrackingIdRepository(Database db)
{
    public TrackingImportResult Import(IEnumerable<string> numbers, string source)
    {
        int added = 0, dup = 0, invalid = 0;
        var msgs = new List<string>();
        using var c = db.Open();
        using var tx = c.BeginTransaction();
        foreach (var raw in numbers)
        {
            var a = TrackingNumbers.Analyze(raw);
            if (a.Normalized.Length == 0) continue;
            if (!a.IsValid)
            {
                invalid++;
                msgs.Add($"{a.Normalized}: {a.Message}");
                continue;
            }
            var exists = c.ExecuteScalar<long>("SELECT COUNT(*) FROM tracking_ids WHERE number=@n", new { n = a.Normalized }, tx) > 0;
            if (exists) { dup++; continue; }
            c.Execute("INSERT INTO tracking_ids(number, format, source, imported_at) VALUES(@n, @f, @s, @d)",
                new { n = a.Normalized, f = a.Format.ToString(), s = source, d = Dt.ToDb(DateTime.Now) }, tx);
            added++;
        }
        tx.Commit();
        return new TrackingImportResult(added, dup, invalid, msgs);
    }

    public List<TrackingIdEntry> List(bool? used = null, string prefix = "")
    {
        using var c = db.Open();
        var sql = "SELECT id, number, format, source, imported_at, used_by_shipment, used_at, note FROM tracking_ids WHERE 1=1";
        if (used == true) sql += " AND (used_by_shipment IS NOT NULL OR used_at IS NOT NULL)";
        if (used == false) sql += " AND used_by_shipment IS NULL AND used_at IS NULL";
        if (!string.IsNullOrEmpty(prefix)) sql += " AND number LIKE @p";
        sql += " ORDER BY number";
        return c.Query<(long id, string number, string format, string source, string imported_at, long? used_by, string? used_at, string note)>(sql, new { p = prefix + "%" })
            .Select(r => new TrackingIdEntry(r.id, r.number, r.format, r.source, Dt.FromDb(r.imported_at) ?? DateTime.MinValue, r.used_by, Dt.FromDb(r.used_at), r.note))
            .ToList();
    }

    /// <summary>A következő fel nem használt, importált azonosító (adott előtaggal), vagy null.</summary>
    public string? NextUnused(string prefix) =>
        List(false, prefix).FirstOrDefault()?.Number;

    /// <summary>A következő szabad azonosító a küldemény jellegének megfelelő formátumban (belföldi 16 jegyű / UPU S10).</summary>
    public string? NextUnused(TrackingFormat format) =>
        List(false).FirstOrDefault(x => x.Format == format.ToString())?.Number;

    public void MarkUsed(string number, long? shipmentId, string note = "")
    {
        using var c = db.Open();
        c.Execute("UPDATE tracking_ids SET used_by_shipment=@s, used_at=@d, note=@n WHERE number=@num",
            new { s = shipmentId, d = Dt.ToDb(DateTime.Now), n = note, num = TrackingNumbers.Normalize(number) });
    }

    public void MarkUnused(string number)
    {
        using var c = db.Open();
        c.Execute("UPDATE tracking_ids SET used_by_shipment=NULL, used_at=NULL WHERE number=@num", new { num = TrackingNumbers.Normalize(number) });
    }

    public void Delete(long id)
    {
        using var c = db.Open();
        c.Execute("DELETE FROM tracking_ids WHERE id=@id AND used_by_shipment IS NULL", new { id });
    }
}

// ======================================================================= Beállítások, kalibráció, profilok

public sealed class SettingsStore(Database db)
{
    public string? GetRaw(string key)
    {
        using var c = db.Open();
        return c.ExecuteScalar<string?>("SELECT value FROM settings WHERE key=@k", new { k = key });
    }

    public void SetRaw(string key, string value)
    {
        using var c = db.Open();
        c.Execute("INSERT INTO settings(key, value) VALUES(@k, @v) ON CONFLICT(key) DO UPDATE SET value=@v", new { k = key, v = value });
    }

    public T Get<T>(string key) where T : new()
    {
        try { return Json.Deserialize<T>(GetRaw(key)) ?? new T(); }
        catch (JsonException) { return new T(); }
    }

    public void Set<T>(string key, T value) => SetRaw(key, Json.Serialize(value));

    public Dictionary<string, string> All()
    {
        using var c = db.Open();
        return c.Query<(string key, string value)>("SELECT key, value FROM settings").ToDictionary(r => r.key, r => r.value);
    }
}

public sealed class CalibrationRepository(Database db)
{
    public CalibrationProfile? Get(CalibrationKey key)
    {
        using var c = db.Open();
        var json = c.ExecuteScalar<string?>("SELECT json FROM calibrations WHERE key=@k", new { k = key.ToStorageKey() });
        return Json.Deserialize<CalibrationProfile>(json);
    }

    public void Save(CalibrationKey key, CalibrationProfile profile)
    {
        using var c = db.Open();
        c.Execute("""
            INSERT INTO calibrations(key, printer, driver, tray, media, template, feed, json, updated_at)
            VALUES(@k, @p, @d, @t, @m, @tp, @f, @j, @u)
            ON CONFLICT(key) DO UPDATE SET json=@j, updated_at=@u
            """, new
        {
            k = key.ToStorageKey(), p = key.PrinterName, d = key.DriverName, t = key.Tray, m = key.MediaSizeKey, tp = key.TemplateId,
            f = key.Feed.ToString(), j = Json.Serialize(profile), u = Dt.ToDb(DateTime.Now),
        });
    }

    public void Delete(CalibrationKey key)
    {
        using var c = db.Open();
        c.Execute("DELETE FROM calibrations WHERE key=@k", new { k = key.ToStorageKey() });
    }

    public List<(CalibrationKey Key, CalibrationProfile Profile, DateTime Updated)> All()
    {
        using var c = db.Open();
        return c.Query<(string printer, string driver, string tray, string media, string template, string feed, string json, string updated_at)>(
                "SELECT printer, driver, tray, media, template, feed, json, updated_at FROM calibrations ORDER BY printer, template")
            .Select(r => (new CalibrationKey(r.printer, r.driver, r.tray, r.media, r.template, Enum.TryParse<FeedEdge>(r.feed, out var fe) ? fe : FeedEdge.ShortEdge),
                Json.Deserialize<CalibrationProfile>(r.json) ?? new CalibrationProfile(), Dt.FromDb(r.updated_at) ?? DateTime.MinValue))
            .ToList();
    }
}

/// <summary>Név → JSON tároló (nyomtatási profilok, importprofilok).</summary>
public sealed class NamedJsonStore<T>(Database db, string table) where T : class
{
    public List<(string Name, T Value)> All()
    {
        using var c = db.Open();
        return c.Query<(string name, string json)>($"SELECT name, json FROM {table} ORDER BY name COLLATE NOCASE")
            .Select(r => (r.name, Json.Deserialize<T>(r.json)!)).Where(r => r.Item2 != null).ToList();
    }

    public T? Get(string name)
    {
        using var c = db.Open();
        return Json.Deserialize<T>(c.ExecuteScalar<string?>($"SELECT json FROM {table} WHERE name=@n", new { n = name }));
    }

    public void Save(string name, T value)
    {
        using var c = db.Open();
        c.Execute($"INSERT INTO {table}(name, json) VALUES(@n, @j) ON CONFLICT(name) DO UPDATE SET json=@j", new { n = name, j = Json.Serialize(value) });
    }

    public void Delete(string name)
    {
        using var c = db.Open();
        c.Execute($"DELETE FROM {table} WHERE name=@n", new { n = name });
    }
}

// ======================================================================= Irányítószámok

public sealed record PostalCodeInfo(string Source, DateTime? ImportedAt, DateTime? SourceDate, int Count);

/// <summary>A Magyar Posta utcajegyzéke (Budapest és a nagyvárosok): közterület → irányítószám.</summary>
public sealed class PostalStreetRepository(Database db)
{
    public void Replace(IEnumerable<(string Code, string City, string Name, string Type)> rows, DateTime? sourceDate)
    {
        using var c = db.Open();
        using var tx = c.BeginTransaction();
        c.Execute("DELETE FROM postal_streets", transaction: tx);
        var items = rows.Where(r => r.Code.Length == 4 && r.City.Length > 0 && r.Name.Length > 0)
            .Select(r => new { c = r.Code, city = r.City, n = r.Name, t = r.Type }).ToList();
        c.Execute("INSERT INTO postal_streets(code, city, name, type) VALUES(@c, @city, @n, @t)", items, tx);
        c.Execute("INSERT INTO meta(key, value) VALUES('postal_streets_info', @v) ON CONFLICT(key) DO UPDATE SET value=@v",
            new { v = Json.Serialize(new PostalCodeInfo("Magyar Posta", DateTime.Now, sourceDate, items.Count)) }, tx);
        tx.Commit();
    }

    public PostalCodeInfo? Info()
    {
        using var c = db.Open();
        return Json.Deserialize<PostalCodeInfo>(c.ExecuteScalar<string?>("SELECT value FROM meta WHERE key='postal_streets_info'"));
    }

    public List<(string Code, string City, string Name, string Type)> All()
    {
        using var c = db.Open();
        return c.Query<(string, string, string, string)>("SELECT code, city, name, type FROM postal_streets").ToList();
    }
}

public sealed class PostalCodeRepository(Database db)
{
    public int Count()
    {
        using var c = db.Open();
        return c.ExecuteScalar<int>("SELECT COUNT(*) FROM postal_codes");
    }

    public void Replace(IEnumerable<(string Code, string City, string Part)> rows, string source, DateTime? sourceDate)
    {
        using var c = db.Open();
        using var tx = c.BeginTransaction();
        c.Execute("DELETE FROM postal_codes", transaction: tx);
        var items = rows.Where(r => r.Code.Length == 4 && !string.IsNullOrWhiteSpace(r.City))
            .Select(r => new { c = r.Code, city = r.City.Trim(), k = TextNormalizer.SearchKey(r.City), p = r.Part ?? "" }).ToList();
        c.Execute("INSERT INTO postal_codes(code, city, city_key, part) VALUES(@c, @city, @k, @p)", items, tx);
        var n = items.Count;
        var info = new PostalCodeInfo(source, DateTime.Now, sourceDate, n);
        c.Execute("INSERT INTO meta(key, value) VALUES('postal_codes_info', @v) ON CONFLICT(key) DO UPDATE SET value=@v", new { v = Json.Serialize(info) }, tx);
        tx.Commit();
    }

    public PostalCodeInfo? Info()
    {
        using var c = db.Open();
        return Json.Deserialize<PostalCodeInfo>(c.ExecuteScalar<string?>("SELECT value FROM meta WHERE key='postal_codes_info'"));
    }

    public List<(string Code, string City, string Part)> All()
    {
        using var c = db.Open();
        return c.Query<(string, string, string)>("SELECT code, city, part FROM postal_codes ORDER BY code, city").ToList();
    }

    public List<string> CitiesFor(string code)
    {
        using var c = db.Open();
        return c.Query<string>("SELECT DISTINCT city FROM postal_codes WHERE code=@c ORDER BY city", new { c = code.Trim() }).ToList();
    }

    public List<string> CodesFor(string city)
    {
        using var c = db.Open();
        return c.Query<string>("SELECT DISTINCT code FROM postal_codes WHERE city_key=@k ORDER BY code", new { k = TextNormalizer.SearchKey(city) }).ToList();
    }

    /// <summary>null = nincs adat (nincs adatbázis vagy ismeretlen kód); true/false = egyezik-e.</summary>
    public bool? Matches(string code, string city)
    {
        var cities = CitiesFor(code);
        if (cities.Count == 0) return Count() == 0 ? null : false;
        var k = TextNormalizer.SearchKey(city);
        return cities.Any(x => TextNormalizer.SearchKey(x) == k || k.StartsWith(TextNormalizer.SearchKey(x), StringComparison.Ordinal));
    }
}
