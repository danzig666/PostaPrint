using PostaPrint.Core.Calibration;
using PostaPrint.Core.Model;
using PostaPrint.Data;

namespace PostaPrint.Tests;

public class DataTests
{
    private static (TempDir Dir, AppPaths Paths, Database Db) NewDb()
    {
        var dir = new TempDir();
        var paths = new AppPaths(Path.Combine(dir.Path, "Adatok"), portable: true);
        paths.EnsureCreated();
        var db = new Database(paths.DatabasePath);
        db.Migrate();
        return (dir, paths, db);
    }

    [Fact]
    public void MigrationsRunStepByStep()
    {
        using var dir = new TempDir();
        var db = new Database(dir.File("m.db"));
        db.Migrate(1);
        Assert.Equal(1, db.GetSchemaVersion());
        db.Migrate();
        Assert.Equal(Database.LatestVersion, db.GetSchemaVersion());
        Assert.Equal("ok", db.IntegrityCheck());
        // Ismételt futtatás nem változtat.
        db.Migrate();
        Assert.Equal(Database.LatestVersion, db.GetSchemaVersion());
    }

    [Fact]
    public void NetworkPathRefused()
    {
        Assert.True(AppPaths.IsNetworkPath(@"\\nas\megosztas\postaprint.db"));
        Assert.Throws<NotSupportedException>(() => new Database(@"\\nas\megosztas\postaprint.db"));
    }

    [Fact]
    public void SeedCreatesOnlyNames()
    {
        var (dir, _, db) = NewDb();
        using var _d = dir;
        var repo = new SenderRepository(db);
        repo.SeedDefaults();
        repo.SeedDefaults();
        var all = repo.GetAll();
        Assert.Equal(2, all.Count);
        Assert.Contains(all, s => s.Name == "KőszeghyArt Bt.");
        Assert.Contains(all, s => s.Name == "T 4 Terv Bt.");
        Assert.All(all, s =>
        {
            Assert.True(s.MailingAddress.IsEmpty);
            Assert.Equal("", s.Email);
            Assert.Equal("", s.Phone);
        });
    }

    [Fact]
    public void RecipientSearchIsAccentInsensitiveAndFindsDuplicates()
    {
        var (dir, _, db) = NewDb();
        using var _d = dir;
        var repo = new RecipientRepository(db);
        var r = new Recipient { Name = "Mintaváros Önkormányzata", Category = RecipientCategory.Onkormanyzat };
        r.Addresses.Add(Samples.Recipient().Address);
        repo.Save(r);
        var many = Enumerable.Range(1, 2000).Select(i =>
        {
            var x = new Recipient { Name = $"Minta Kft. {i}" };
            x.Addresses.Add(new PostalAddress { PostalCode = "1111", City = "Budapest", StreetName = "Példa", StreetType = "utca", HouseNumber = $"{i}." });
            return x;
        });
        repo.SaveMany(many);
        Assert.Equal(2001, repo.Count());
        var found = repo.Search(new RecipientQuery { Text = "mintavaros onkorm" });
        Assert.Single(found);
        var dup = new Recipient { Name = "MINTAVÁROS önkormányzata" };
        dup.Addresses.Add(Samples.Recipient().Address);
        Assert.Single(repo.FindDuplicates(dup));
    }

    [Fact]
    public void ShipmentSaveAssignsInternalIdAndRejectsDuplicateTracking()
    {
        var (dir, _, db) = NewDb();
        using var _d = dir;
        var repo = new ShipmentRepository(db);
        var id = Samples.DomesticId("RL", "000000042");
        var a = Samples.Shipment(); a.InternalId = ""; a.TrackingNumber = id;
        repo.Save(a);
        Assert.Matches(@"^PP-\d{4}-\d{6}$", a.InternalId);
        var b = Samples.Shipment(); b.InternalId = ""; b.TrackingNumber = id;
        Assert.Throws<DuplicateTrackingException>(() => repo.Save(b));

        var copy = repo.Get(a.Id)!.CopyAsNew();
        Assert.Equal("", copy.TrackingNumber);
        Assert.Equal(ShipmentStatus.Draft, copy.Status);
        repo.Save(copy);
        Assert.NotEqual(a.InternalId, copy.InternalId);
        Assert.Equal(2, repo.Search(new ShipmentQuery()).Count);
    }

    [Fact]
    public void TrackingIdImportTracksUsage()
    {
        var (dir, _, db) = NewDb();
        using var _d = dir;
        var repo = new TrackingIdRepository(db);
        var a = Samples.DomesticId("RL", "000000101");
        var b = Samples.DomesticId("RL", "000000102");
        var r = repo.Import(new[] { a, b, a, "RL0000000000000000" }, "teszt");
        Assert.Equal(2, r.Added);
        Assert.Equal(1, r.Duplicates);
        Assert.Equal(1, r.Invalid);
        Assert.Equal(a, repo.NextUnused("RL"));
        repo.MarkUsed(a, null);
        Assert.Equal(b, repo.NextUnused("RL"));
        Assert.Single(repo.List(used: true));
        repo.MarkUnused(a);
        Assert.Equal(2, repo.List(used: false).Count);
    }

    [Fact]
    public void CalibrationStoredPerKey()
    {
        var (dir, _, db) = NewDb();
        using var _d = dir;
        var repo = new CalibrationRepository(db);
        var k1 = new CalibrationKey("Xerox", "drv", "Bypass", "229.0x162.0", "env-c5", FeedEdge.ShortEdge);
        var k2 = k1 with { Tray = "Tray1" };
        repo.Save(k1, new CalibrationProfile { OffsetXMm = 0.4 });
        Assert.Equal(0.4, repo.Get(k1)!.OffsetXMm, 9);
        Assert.Null(repo.Get(k2));
    }

    [Fact]
    public void BackupAndRestoreRoundTrip()
    {
        var (dir, paths, db) = NewDb();
        using var _d = dir;
        var senders = new SenderRepository(db);
        senders.Save(new SenderProfile { Name = "Első" });
        File.WriteAllText(Path.Combine(paths.TemplatesDirectory, "sajat.json"), "{}");
        Directory.CreateDirectory(paths.ProofsDirectory);
        File.WriteAllText(Path.Combine(paths.ProofsDirectory, "igazolas.pdf"), "%PDF-");
        var backups = Path.Combine(dir.Path, "Mentesek");
        var zip = new BackupService(paths, db).CreateBackup(backups);

        senders.Save(new SenderProfile { Name = "Második" });
        File.Delete(Path.Combine(paths.TemplatesDirectory, "sajat.json"));
        File.Delete(Path.Combine(paths.ProofsDirectory, "igazolas.pdf"));
        var safety = new BackupService(paths, db).Restore(zip, backups);

        Assert.True(File.Exists(safety));
        var names = new SenderRepository(db).GetAll().Select(s => s.Name).ToList();
        Assert.Contains("Első", names);
        Assert.DoesNotContain("Második", names);
        Assert.True(File.Exists(Path.Combine(paths.TemplatesDirectory, "sajat.json")));
        Assert.True(File.Exists(Path.Combine(paths.ProofsDirectory, "igazolas.pdf")));
    }

    [Fact]
    public void RestoreRejectsForeignZip()
    {
        var (dir, paths, db) = NewDb();
        using var _d = dir;
        var bad = dir.File("rossz.zip");
        using (var z = System.IO.Compression.ZipFile.Open(bad, System.IO.Compression.ZipArchiveMode.Create))
            z.CreateEntry("valami.txt");
        Assert.Throws<InvalidDataException>(() => new BackupService(paths, db).Restore(bad, Path.Combine(dir.Path, "Mentesek")));
    }

    [Fact]
    public void BackupPruneKeepsNewest()
    {
        using var dir = new TempDir();
        for (var i = 0; i < 5; i++)
        {
            var f = dir.File($"{BackupService.Prefix}2026120{i}-000000.zip");
            File.WriteAllText(f, "");
            File.SetLastWriteTime(f, new DateTime(2026, 12, 1).AddDays(i));
        }
        BackupService.Prune(dir.Path, 3);
        Assert.Equal(3, BackupService.ListBackups(dir.Path).Count);
    }
}
