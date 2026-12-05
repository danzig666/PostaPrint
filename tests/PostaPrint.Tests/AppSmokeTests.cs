using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PostaPrint.App;
using PostaPrint.App.Views;
using PostaPrint.Core.Model;
using PostaPrint.Data;
using PostaPrint.Integrations;
using PostaPrint.Printing;

namespace PostaPrint.Tests;

/// <summary>Kitalált bemutató-adatok egy (ideiglenes) adatkönyvtárba. Valós adatkönyvtárat nem érint.</summary>
public static class DemoData
{
    public static void Populate(AppPaths paths)
    {
        paths.EnsureCreated();
        var db = new Database(paths.DatabasePath);
        db.Migrate();
        var senders = new SenderRepository(db);
        senders.SeedDefaults();
        // Kitalált bemutató-feladó; az előre létrehozott (valódi nevű) profilok üresen maradnak.
        var first = new SenderProfile
        {
            Name = "Minta Feladó Bt.",
            MailingAddress = new PostalAddress { PostalCode = "9999", City = "Mintafalu", StreetName = "Bemutató", StreetType = "utca", HouseNumber = "1." },
            ProofEmail = "igazolas@pelda.invalid",
        };
        first.Id = senders.Save(first);

        var samples = FindSamples();
        var t = CsvReader.Read(samples);
        var rows = RecipientImporter.Convert(t, RecipientImporter.AutoMap(t));
        var recipients = new RecipientRepository(db);
        recipients.SaveMany(rows.Select(r => r.Recipient));
        var all = recipients.GetAll();
        all[0].IsFavorite = true;
        recipients.Save(all[0]);

        var ids = new TrackingIdRepository(db);
        ids.Import(Enumerable.Range(1, 5).Select(i => Samples.DomesticId("RL", $"99000000{i}")), "Bemutató (kitalált azonosítók)");
        var shipments = new ShipmentRepository(db);
        var kinds = new[] { ShipmentKind.Registered, ShipmentKind.RegisteredReturnReceipt, ShipmentKind.OfficialDocument, ShipmentKind.Ordinary };
        for (var i = 0; i < 4; i++)
        {
            var r = all[i];
            var s = new Shipment
            {
                SenderId = first.Id, Sender = first.Clone(),
                Recipient = new RecipientSnapshot { RecipientId = r.Id, Name = r.Name, Department = r.Department, Address = r.PrimaryAddress.Clone() },
                Kind = kinds[i], Services = ServiceRules.ServicesFor(kinds[i]), EnvelopeCode = i % 2 == 0 ? "C5" : "DL",
                ProjectName = "Bemutató", BatchId = "BDEMO", Status = i == 0 ? ShipmentStatus.Posted : ShipmentStatus.ReadyToPrint,
                TrackingNumber = i < 2 ? Samples.DomesticId("RL", $"99000000{i + 1}") : "",
            };
            shipments.Save(s);
            if (s.TrackingNumber.Length > 0) ids.MarkUsed(s.TrackingNumber, s.Id);
        }
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
    }

    public static string FindSamples()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
        {
            var p = Path.Combine(d.FullName, "samples", "minta-cimzettek.csv");
            if (File.Exists(p)) return p;
        }
        throw new FileNotFoundException("samples/minta-cimzettek.csv");
    }
}

public class DemoDataGenerator
{
    /// <summary>POSTAPRINT_DEMO_DIR esetén bemutató-adatkönyvtárat készít (képernyőképekhez).</summary>
    [Fact]
    public void CreateDemoDirectory()
    {
        var dir = Environment.GetEnvironmentVariable("POSTAPRINT_DEMO_DIR");
        if (string.IsNullOrEmpty(dir)) return;
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        DemoData.Populate(new AppPaths(dir, portable: true));
        var forms = Environment.GetEnvironmentVariable("POSTAPRINT_FORMS_DIR");
        if (!string.IsNullOrEmpty(forms))
            foreach (var f in Directory.EnumerateFiles(forms, "*.pdf").Where(f => Path.GetFileName(f) is "3000220.pdf" or "3000400.pdf"))
                File.Copy(f, Path.Combine(dir, "HivatalosNyomtatvanyok", Path.GetFileName(f)), true);
    }
}

/// <summary>
/// Felületi füstteszt: a főablak és minden oldal létrehozása, megjelenítése és kirajzolása (STA szálon,
/// ideiglenes adatkönyvtárral). Valódi nyomtatót nem használ.
/// </summary>
[Collection("WPF")]
public class AppSmokeTests
{
    [Fact]
    public void EveryPageConstructsAndRenders()
    {
        using var tmp = new TempDir();
        Exception? failure = null;
        var rendered = new List<string>();
        var th = new Thread(() =>
        {
            try
            {
                SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
                var paths = new AppPaths(Path.Combine(tmp.Path, "Adatok"), portable: true);
                DemoData.Populate(paths);
                var app = Application.Current as PostaPrint.App.App ?? new PostaPrint.App.App();
                app.InitializeComponent();
                PostaPrint.App.App.Initialize(paths);
                var w = new MainWindow { Left = -20000, Top = -20000, ShowActivated = false, ShowInTaskbar = false, Width = 1500, Height = 900 };
                w.Show();
                foreach (var key in new[] { "shipment", "envelope", "forms", "bulk", "addresses", "senders", "register", "templates", "printers", "tracking", "settings" })
                {
                    w.Navigate(key);
                    DoEvents();
                    var content = (FrameworkElement)w.Content;
                    content.UpdateLayout();
                    var bmp = new RenderTargetBitmap(Math.Max(1, (int)content.ActualWidth), Math.Max(1, (int)content.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                    bmp.Render(content);
                    rendered.Add(key);
                }
                // Párbeszédablakok: létrehozás, megjelenítés, kirajzolás, bezárás.
                var services = PostaPrint.App.App.Services;
                var shipments = services.Shipments.Search(new ShipmentQuery()).OrderBy(s => s.Id).ToList();
                var kinds = shipments.SelectMany(s => services.Documents.RequiredKinds(s)).Distinct().ToList();
                var steps = ShipmentPage.BuildSteps(shipments, kinds);
                var dialogs = new Window[]
                {
                    new PrintAllWindow(steps),
                    new PdfExportWindow(shipments[1]),
                    new ImportWindow(saveToAddressBook: false, DemoData.FindSamples()),
                    new CalibrationWindow(null),
                    new LabelSheetWindow(shipments),
                    new PasteAddressWindow("Mintaváros Önkormányzata\n1234 Mintaváros, Fő tér 12."),
                };
                foreach (var d in dialogs)
                {
                    d.Owner = w; d.Left = -20000; d.Top = -20000; d.ShowActivated = false; d.ShowInTaskbar = false;
                    d.Show();
                    DoEvents();
                    var c = (FrameworkElement)d.Content;
                    var bmp = new RenderTargetBitmap(Math.Max(1, (int)c.ActualWidth), Math.Max(1, (int)c.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                    bmp.Render(c);
                    d.Close();
                    rendered.Add(d.GetType().Name);
                }

                // Teljes nyomtatási folyamat a szimulált nyomtatóval: minden lépés, minden oldal pontos méretben.
                foreach (var step in steps)
                {
                    Assert.All(step.ShipmentIds, id => Assert.Contains(step.Document.Kind, services.Documents.RequiredKinds(shipments.Single(s => s.Id == id))));
                    var job = services.Documents.BuildJob(step.Document, step.Profile, step.Title, step.PrintBackground);
                    var task = services.SimulatedPrinter.PrintAsync(job);
                    var frame = new System.Windows.Threading.DispatcherFrame();
                    task.ContinueWith(_ => frame.Continue = false, TaskScheduler.Default);
                    System.Windows.Threading.Dispatcher.PushFrame(frame);
                    var result = task.GetAwaiter().GetResult();
                    Assert.Equal(PrintOutcome.Simulated, result.Outcome);
                    var size = PostaPrint.Rendering.PdfPageInfo.GetPageSizeMm(result.OutputFile!, 0);
                    var expected = PrintDocumentBuilder.PhysicalSize(step.Document.Template.Size, step.Profile.RotationDeg);
                    Assert.Equal(expected.Width, size.Width, 1);
                    Assert.Equal(expected.Height, size.Height, 1);
                    Assert.Equal(job.Pages.Count, PostaPrint.Rendering.PdfPageInfo.PageCount(result.OutputFile!));
                    rendered.Add("print:" + step.Title);
                }
                w.Close();
            }
            catch (Exception ex) { failure = ex; }
            finally { System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        });
        th.SetApartmentState(ApartmentState.STA);
        th.IsBackground = true;
        th.Start();
        Assert.True(th.Join(TimeSpan.FromMinutes(3)), "A WPF-füstteszt szála nem fejeződött be: " + string.Join(", ", rendered));
        Assert.Null(failure);
        Assert.Equal(17, rendered.Count(r => !r.StartsWith("print:", StringComparison.Ordinal)));
        Assert.True(rendered.Count(r => r.StartsWith("print:", StringComparison.Ordinal)) >= 3, string.Join(", ", rendered));
    }

    private static void DoEvents()
    {
        var frame = new System.Windows.Threading.DispatcherFrame();
        System.Windows.Threading.Dispatcher.CurrentDispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle,
            new Action(() => frame.Continue = false));
        System.Windows.Threading.Dispatcher.PushFrame(frame);
    }
}

public class DocumentServiceTests
{
    [Fact]
    public void PrintJobUsesStoredCalibrationAndSimulatedPrinterByDefault()
    {
        using var tmp = new TempDir();
        var paths = new AppPaths(Path.Combine(tmp.Path, "Adatok"), portable: true);
        DemoData.Populate(paths);
        var services = new PostaPrint.App.Services.AppServices(paths);
        var s = services.Shipments.Search(new ShipmentQuery())[0];
        var profile = services.Documents.ProfileFor(DocumentKind.Envelope);
        Assert.Equal(SimulatedPrintBackend.PrinterName, profile.PrinterName);
        var doc = services.Documents.Prepare(s, DocumentKind.Envelope, PostaPrint.Rendering.RenderLayers.Print);
        var key = services.Documents.CalibrationKeyFor(profile, doc.Template);
        services.Calibrations.Save(key, new PostaPrint.Core.Calibration.CalibrationProfile { OffsetXMm = 0.7 });
        var job = services.Documents.BuildJob(doc, profile, "teszt", printBackground: false);
        Assert.Equal(0.7, job.Calibration.OffsetXMm, 9);
        // Általános (sablontól független) kalibráció is érvényes, ha nincs pontos.
        services.Calibrations.Delete(key);
        services.Calibrations.Save(key with { TemplateId = "*" }, new PostaPrint.Core.Calibration.CalibrationProfile { OffsetYMm = -0.4 });
        Assert.Equal(-0.4, services.Documents.BuildJob(doc, profile, "teszt", false).Calibration.OffsetYMm, 9);
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
    }

    [Fact]
    public void ExportShipmentPdfHasMixedPageSizes()
    {
        using var tmp = new TempDir();
        var paths = new AppPaths(Path.Combine(tmp.Path, "Adatok"), portable: true);
        DemoData.Populate(paths);
        var services = new PostaPrint.App.Services.AppServices(paths);
        var s = services.Shipments.Search(new ShipmentQuery()).First(x => x.Kind == ShipmentKind.RegisteredReturnReceipt);
        var pdf = tmp.File("k.pdf");
        services.Documents.ExportShipmentPdf(s, services.Documents.RequiredKinds(s), PostaPrint.App.Services.PdfExportMode.DataOnly, pdf);
        var env = PostaPrint.Core.Model.EnvelopeSizes.Resolve(s.EnvelopeCode)!.Landscape;
        var p0 = PostaPrint.Rendering.PdfPageInfo.GetPageSizeMm(pdf, 0);
        var p1 = PostaPrint.Rendering.PdfPageInfo.GetPageSizeMm(pdf, 1);
        Assert.Equal(env.Width, p0.Width, 1);
        Assert.Equal(165.13, p1.Width, 1);
        Assert.Equal(119.0, p1.Height, 1);
        var name = services.Documents.SuggestFileName(s, DocumentKind.Envelope);
        Assert.Matches(@"^\d{4}-\d{2}-\d{2}_.+_Boritek_(C5|DL)\.pdf$", name);
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
    }
}

public class PdfDirectoryTests
{
    [Fact]
    public void RememberedDirectoryDoesNotNestOrDrift()
    {
        using var tmp = new TempDir();
        var paths = new AppPaths(Path.Combine(tmp.Path, "Adatok"), portable: true);
        DemoData.Populate(paths);
        var services = new PostaPrint.App.Services.AppServices(paths);
        services.Settings.SubfolderBySender = true;
        services.Settings.SubfolderByDate = true;
        var s = services.Shipments.Search(new ShipmentQuery())[0];
        var root = tmp.File("Kimenet");
        services.Settings.PdfDirectory = root;
        // Kétszeri export az alapértelmezett helyre: a gyökér változatlan marad.
        for (var i = 0; i < 2; i++)
        {
            var dir = services.Documents.DefaultPdfDirectory(s);
            Assert.StartsWith(root, dir);
            services.Settings.LastPdfDirectory = services.Documents.RootForRemember(dir, s);
            Directory.CreateDirectory(services.Settings.LastPdfDirectory);
            Assert.Equal(Path.GetFullPath(root), services.Settings.LastPdfDirectory);
        }
        // Kézzel választott (nem automatikus) mappa: azt jegyzi meg, nem a szülőjét.
        var manual = tmp.File("Kezi");
        Directory.CreateDirectory(manual);
        Assert.Equal(Path.GetFullPath(manual), services.Documents.RootForRemember(manual, s));
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
    }
}

[Collection("WPF")]
public class PostalAutoFillTests
{
    private static PostalCodeLookup MakeLookup(TempDir tmp)
    {
        var db = new Database(tmp.File("p.db"));
        db.Migrate();
        var repo = new PostalCodeRepository(db);
        repo.Replace(new[] { ("9700", "Szombathely", ""), ("1173", "Budapest", "XVII. kerület"), ("1174", "Budapest", "XVII. kerület"),
            ("2000", "Szentendre", ""), ("8999", "Csesztreg", ""), ("8999", "Kerkafalva", "") }, "teszt", null);
        var l = new PostalCodeLookup(repo);
        l.Reload();
        return l;
    }

    [Fact]
    public void ShipmentFormFillsCityFromCodeAndCodeFromCity()
    {
        using var tmp = new TempDir();
        var lookup = MakeLookup(tmp);
        var old = PostaPrint.App.ViewModels.ShipmentViewModel.Lookup;
        PostaPrint.App.ViewModels.ShipmentViewModel.Lookup = () => lookup;
        try
        {
            var vm = new PostaPrint.App.ViewModels.ShipmentViewModel();
            vm.Load(new Shipment());
            vm.PostalCode = "9700";
            Assert.Equal("Szombathely", vm.City);
            vm.PostalCode = "1173";                 // általunk kitöltött település frissül
            Assert.Equal("Budapest", vm.City);
            Assert.Contains("XVII. kerület", vm.PostalHint);

            vm.City = "Saját Város";                 // a felhasználó által beírtat nem írjuk felül
            vm.PostalCode = "9700";
            Assert.Equal("Saját Város", vm.City);

            var vm2 = new PostaPrint.App.ViewModels.ShipmentViewModel();
            vm2.Load(new Shipment());
            vm2.PostalCode = "8999";                 // több település: nincs találgatás, csak lista
            Assert.Equal("", vm2.City);
            Assert.Equal(new[] { "Csesztreg", "Kerkafalva" }, vm2.CitySuggestions);

            var vm3 = new PostaPrint.App.ViewModels.ShipmentViewModel();
            vm3.Load(new Shipment());
            vm3.City = "szombathely";                // egyetlen irányítószám → kitöltés
            Assert.Equal("9700", vm3.PostalCode);
            vm3.City = "Budapest";                   // több irányítószám → a korábbi automatikus kitöltés törlődik
            Assert.Equal("", vm3.PostalCode);
        }
        finally
        {
            PostaPrint.App.ViewModels.ShipmentViewModel.Lookup = old;
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        }
    }

    [Fact]
    public void BuiltInPostalCodesLoadOnceOnFirstStart()
    {
        if (!File.Exists(PostaPrint.App.Services.AppServices.BuiltInPostalCodesFile)) return; // internet nélküli build
        using var tmp = new TempDir();
        var services = new PostaPrint.App.Services.AppServices(new AppPaths(Path.Combine(tmp.Path, "Adatok"), portable: true));
        Assert.True(services.EnsureBuiltInPostalCodes());
        Assert.False(services.EnsureBuiltInPostalCodes());
        Assert.Equal(new[] { "Szombathely" }, services.PostalLookup.CitiesFor("9700"));
        Assert.Contains("Budapest", services.PostalLookup.CitiesFor("1011"));
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
    }
}

/// <summary>Kis képernyő / nagy méretezés: az ablak mindig a munkaterületre kerül.</summary>
public class WindowFitTests
{
    private static readonly PostaPrint.App.Services.WindowFit.Box Work = new(0, 0, 1366, 728);

    [Fact]
    public void OversizedWindowIsShrunkAndTitleBarStaysVisible()
    {
        // 1500×920 DIP 125%-on, középre igazítva: a teteje negatív lenne.
        var fit = PostaPrint.App.Services.WindowFit.Clamp(new(-254, -355, 1875, 1150), Work);
        Assert.Equal(new PostaPrint.App.Services.WindowFit.Box(0, 0, 1366, 728), fit);
        Assert.True(PostaPrint.App.Services.WindowFit.TooBig(new(-254, -355, 1875, 1150), Work));
    }

    [Fact]
    public void WindowOffScreenIsMovedBackWithoutResizing()
    {
        var fit = PostaPrint.App.Services.WindowFit.Clamp(new(1000, 600, 800, 500), Work);
        Assert.Equal(new PostaPrint.App.Services.WindowFit.Box(566, 228, 800, 500), fit);
        Assert.False(PostaPrint.App.Services.WindowFit.TooBig(new(1000, 600, 800, 500), Work));
    }

    [Fact]
    public void FittingWindowIsLeftAlone()
    {
        var b = new PostaPrint.App.Services.WindowFit.Box(100, 50, 900, 600);
        Assert.Equal(b, PostaPrint.App.Services.WindowFit.Clamp(b, Work));
    }

    [Fact]
    public void SecondMonitorWorkAreaWithNegativeOrigin()
    {
        var left = new PostaPrint.App.Services.WindowFit.Box(-1280, 0, 1280, 984);
        var fit = PostaPrint.App.Services.WindowFit.Clamp(new(-1300, -40, 900, 600), left);
        Assert.Equal(new PostaPrint.App.Services.WindowFit.Box(-1280, 0, 900, 600), fit);
    }
}

/// <summary>Utcanév-javaslatok: Posta-utcajegyzék (nagyvárosok) + OpenStreetMap-lista (többi település).</summary>
public class StreetLookupTests
{
    private static StreetLookup Make(TempDir tmp)
    {
        var tsv = tmp.File("u.tsv");
        File.WriteAllLines(tsv, new[]
        {
            "# megjegyzés",
            "9730\tKőszeg\tAdy Endre\tutca",
            "9730\tKőszeg\tFő\ttér",
            "4400\tNyíregyháza\tAkácos\tutca",
            "4481\tNyíregyháza\tAkácos\tutca",
            "4481\tNyíregyháza\tSóstói\tút",
            "\tNyíregyháza\tKód Nélküli\tköz",
            "1111\tBudapest\tOSM Utca\tutca",   // a Posta adatai felülírják
        });
        var l = new StreetLookup
        {
            CodesForCity = c => c.StartsWith("Ny", StringComparison.Ordinal) ? new[] { "4400", "4481" } : new[] { "9730" },
        };
        l.Load(new[]
        {
            ("1132", "Budapest", "Váci", "út"), ("1134", "Budapest", "Váci", "út"), ("1173", "Budapest", "Pesti", "út"),
            ("1173", "Budapest", "500.", "utca"),
        }, tsv);
        return l;
    }

    [Fact]
    public void OfficialCitiesUsePostaDataFilteredByCode()
    {
        using var tmp = new TempDir();
        var l = Make(tmp);
        Assert.Equal(new[] { "500. utca", "Pesti út" }, l.StreetsFor("1173", "Budapest").Select(e => e.Display));
        var all = l.StreetsFor("", "budapest");
        Assert.DoesNotContain(all, e => e.Name == "OSM Utca");
        Assert.Equal(new[] { "1132", "1134" }, all.Single(e => e.Name == "Váci").Codes);
        Assert.Equal("1132, 1134", all.Single(e => e.Name == "Váci").Detail);
        Assert.Equal(3, l.StreetsFor("9999", "Budapest").Count); // ismeretlen kód: a város összes utcája
    }

    [Fact]
    public void OsmCitiesFilterOnlyWhenTheCityHasSeveralCodes()
    {
        using var tmp = new TempDir();
        var l = Make(tmp);
        Assert.Equal(2, l.StreetsFor("1234", "Kőszeg").Count);          // egy kódú település: a kód nem szűr
        Assert.Equal(new[] { "Akácos utca", "Kód Nélküli köz", "Sóstói út" }, l.StreetsFor("4481", "Nyíregyháza").Select(e => e.Display));
        Assert.Equal(new[] { "Akácos utca", "Kód Nélküli köz" }, l.StreetsFor("4400", "Nyíregyháza").Select(e => e.Display));
        Assert.Empty(l.StreetsFor("9730", "Ismeretlenfalva"));
        Assert.Empty(l.StreetsFor("9730", ""));
    }

    [Fact]
    public void FilterRanksPrefixThenWordStartThenContainsIgnoringAccents()
    {
        var s = new[] { "Kossuth Lajos utca", "Petőfi utca", "Ady Endre utca", "Kis köz", "Árpád út" }
            .Select(d => { var p = d.Split(' '); return new StreetEntry(string.Join(' ', p[..^1]), p[^1], Array.Empty<string>()); })
            .ToList();
        Assert.Equal(new[] { "Árpád út" }, StreetLookup.Filter(s, "arp").Select(e => e.Display));
        Assert.Equal(new[] { "Kossuth Lajos utca", "Kis köz" }, StreetLookup.Filter(s, "k").Select(e => e.Display).Take(2));
        Assert.Equal("Petőfi utca", StreetLookup.Filter(s, "PETOFI")[0].Display);
        Assert.Equal(new[] { "Kossuth Lajos utca" }, StreetLookup.Filter(s, "lajos").Select(e => e.Display));
        Assert.Equal("Ady Endre", StreetLookup.Exact(s, "ady endre UTCA")!.Name);
        Assert.Null(StreetLookup.Exact(s, "Ady"));
        Assert.Equal(5, StreetLookup.Filter(s, "").Count);
    }

    [Fact]
    public void StreetBoxSuggestsAndFillsNameTypeAndMissingCode()
    {
        using var tmp = new TempDir();
        var l = Make(tmp);
        var old = PostaPrint.App.Controls.StreetBox.Source;
        PostaPrint.App.Controls.StreetBox.Source = () => l;
        try
        {
            RenderingTests.RunStaSync(() =>
            {
                var box = new PostaPrint.App.Controls.StreetBox { City = "Budapest", PostalCode = "" };
                var w = new Window { Content = box, Width = 400, Height = 200, ShowActivated = false, ShowInTaskbar = false, Left = -10000 };
                w.Show();
                try
                {
                    box.Text = "vac";
                    var s = box.Suggestions();
                    Assert.Equal("Váci út", Assert.Single(s).Display);
                    box.Choose(s[0]);
                    Assert.Equal("Váci", box.Text);
                    Assert.Equal("út", box.StreetType);
                    Assert.Equal("", box.PostalCode);          // két kód: nem találgat

                    box.Text = "pesti";
                    box.Choose(box.Suggestions()[0]);
                    Assert.Equal("1173", box.PostalCode);      // egyetlen kód: kitölti

                    box.PostalCode = "1132";
                    box.Text = "";
                    Assert.Equal(new[] { "Váci út" }, box.Suggestions(all: true).Select(e => e.Display));
                    box.OpenDropDown(all: true);
                    Assert.True(box.IsDropDownOpen);
                }
                finally { w.Close(); }
                return 0;
            });
        }
        finally { PostaPrint.App.Controls.StreetBox.Source = old; }
    }

    [Fact]
    public void BuiltInStreetDataCoversPostaCitiesAndTheRestOfTheCountry()
    {
        if (!File.Exists(PostaPrint.App.Services.AppServices.BuiltInPostalCodesFile)) return; // internet nélküli build
        using var tmp = new TempDir();
        var services = new PostaPrint.App.Services.AppServices(new AppPaths(Path.Combine(tmp.Path, "Adatok"), portable: true));
        services.EnsureBuiltInPostalCodes();
        services.EnsureStreets();
        var bp = services.Streets.StreetsFor("1132", "Budapest");
        Assert.Contains(bp, e => e.Display == "Váci út");
        Assert.All(bp, e => Assert.Contains("1132", e.Codes));
        Assert.Contains(services.Streets.StreetsFor("", "Miskolc"), e => e.Type == "utca");
        Assert.Contains(services.Streets.StreetsFor("9730", "Kőszeg"), e => e.Display == "Ady Endre utca");
        Assert.True(services.Streets.CityCount > 3000, $"csak {services.Streets.CityCount} település");
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
    }
}
