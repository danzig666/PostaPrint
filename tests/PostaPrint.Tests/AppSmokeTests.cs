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
        var first = senders.GetAll()[0];
        first.MailingAddress = new PostalAddress { PostalCode = "9999", City = "Mintafalu", StreetName = "Bemutató", StreetType = "utca", HouseNumber = "1." };
        first.ProofEmail = "igazolas@pelda.invalid";
        senders.Save(first);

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
                w.Close();
            }
            catch (Exception ex) { failure = ex; }
            finally { System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        });
        th.SetApartmentState(ApartmentState.STA);
        th.Start();
        th.Join(TimeSpan.FromMinutes(3));
        Assert.Null(failure);
        Assert.Equal(11, rendered.Count);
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
