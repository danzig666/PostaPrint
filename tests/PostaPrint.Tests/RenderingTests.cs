using PostaPrint.Core.Calibration;
using PostaPrint.Core.Geometry;
using PostaPrint.Core.Model;
using PostaPrint.Printing;
using PostaPrint.Rendering;
using PostaPrint.Templates;

namespace PostaPrint.Tests;

[Collection("WPF")]
public class RenderingTests
{
    /// <summary>
    /// A hivatalos PDF-ek nincsenek a tárolóban (a Posta tulajdona). Ha a POSTAPRINT_FORMS_DIR
    /// környezeti változó egy letöltött példányokat tartalmazó mappára mutat, a háttér-tesztek is lefutnak.
    /// </summary>
    private static string FormsDir => Environment.GetEnvironmentVariable("POSTAPRINT_FORMS_DIR") is { Length: > 0 } d
        ? d : Path.Combine(AppContext.BaseDirectory, "BeepitettNyomtatvanyok");

    private static readonly LayoutEngine Engine = LayoutEngine.Default;

    private static RenderedDocument Render(DocumentTemplate t, Shipment? s = null, RenderLayers layers = RenderLayers.Preview, bool backs = false)
    {
        var data = DocumentDataBuilder.Build(s ?? Samples.Shipment(ShipmentKind.RegisteredReturnReceipt, ServiceRules.ServicesFor(ShipmentKind.RegisteredReturnReceipt)),
            new DocumentOptions(), new DateTime(2026, 12, 4));
        return Engine.Layout(t, data, new LayoutOptions { Layers = layers, IncludeBackSides = backs, OfficialFormsDirectory = FormsDir });
    }

    public static IEnumerable<object[]> AllTemplates() => BuiltInTemplates.All().Select(t => new object[] { t.Id });

    [Theory]
    [MemberData(nameof(AllTemplates))]
    public void EveryBuiltInTemplateLaysOutWithoutErrors(string id)
    {
        var t = BuiltInTemplates.All().Single(x => x.Id == id);
        var doc = Render(t);
        Assert.NotEmpty(doc.Pages);
        Assert.DoesNotContain(doc.Issues, i => i.Severity == Severity.Error);
        foreach (var p in doc.Pages)
        {
            // Minden nyomtatandó tartalom a lapon belül van.
            var sheet = new RectMm(0, 0, p.Size.Width, p.Size.Height).Inflate(0.01);
            foreach (var (eid, b) in p.ElementBounds)
                Assert.True(sheet.Contains(b), $"{id}/{eid}: {b} kilóg a lapról ({p.Size})");
        }
    }

    [Fact]
    public void PostingReceiptHasMeasuredSize()
    {
        var t = BuiltInTemplates.PostingReceipt();
        Assert.Equal(165.13, t.Size.Width, 2);
        Assert.Equal(119.0, t.Size.Height, 2);
        Assert.Equal(2, t.Pages.Count);
        Assert.True(t.Pages[1].IsBackSide);
    }

    [Fact]
    public void PostingReceiptMarksRegisteredAndReturnReceipt()
    {
        var doc = Render(BuiltInTemplates.PostingReceipt(), layers: RenderLayers.Print);
        var page = doc.Pages[0];
        var markIds = page.Items.OfType<TextPrimitive>().Select(x => x.ElementId)
            .Concat(page.Items.OfType<LinePrimitive>().Select(x => x.ElementId)).Distinct().ToList();
        var t = BuiltInTemplates.PostingReceipt();
        var registered = t.Pages[0].Elements.Single(e => e.Binding == "service.registered");
        var tv = t.Pages[0].Elements.Single(e => e.Binding == "service.returnReceipt");
        Assert.Contains(registered.Id, markIds);
        Assert.Contains(tv.Id, markIds);
    }

    [Fact]
    public void LongNameShrinksOrWrapsWithinBox()
    {
        var s = Samples.Shipment();
        s.Recipient.Name = "Nagyon Hosszú Nevű Mintaváros-Kistérségi Többcélú Önkormányzati Társulás Munkaszervezete és Pénzügyi Osztálya";
        var t = BuiltInTemplates.Envelope(EnvelopeSizes.Find("DL")!);
        var doc = Render(t, s, RenderLayers.Print);
        var recip = t.Pages[0].Elements.First(e => e.Binding == "recipient.lines");
        var bounds = doc.Pages[0].ElementBounds[recip.Id];
        Assert.True(bounds.Width <= recip.Width + 0.01);
        Assert.True(bounds.Height <= recip.Height + 0.01);
        Assert.Contains(doc.Pages[0].Items.OfType<TextPrimitive>(), x => x.ElementId == recip.Id);
    }

    [Fact]
    public void WrapBreaksAtWordsAndKeepsAccents()
    {
        var font = new FontSpec("Arial", 10, false, false);
        var lines = Engine.Wrap("Árvíztűrő tükörfúrógép őrző űrhajó", 30, font);
        Assert.True(lines.Count > 1);
        Assert.Equal("Árvíztűrő tükörfúrógép őrző űrhajó", string.Join(" ", lines));
        Assert.All(lines, l => Assert.True(Engine.Measurer.MeasureWidthMm(l, font) <= 30.01));
    }

    [Fact]
    public void MeasurerMatchesKnownArialWidth()
    {
        // Arial „M” előrelépése 0,833 em → 10 pt-nál 2,939 mm.
        var w = Engine.Measurer.MeasureWidthMm("M", new FontSpec("Arial", 10, false, false));
        Assert.Equal(0.833 * Units.PtToMm(10), w, 2);
    }

    [Fact]
    public void EnvelopeKeepsBottom15mmAndRecipientFontAtLeast10pt()
    {
        foreach (var code in new[] { "C6", "DL", "C5", "C4" })
        {
            var t = BuiltInTemplates.Envelope(EnvelopeSizes.Find(code)!);
            var doc = Render(t, layers: RenderLayers.Print);
            var page = doc.Pages[0];
            var h = page.Size.Height;
            var recipientId = t.Pages[0].Elements.First(e => e.Binding == "recipient.lines").Id;
            Assert.True(page.ElementBounds[recipientId].Bottom <= h - 15 + 0.01, $"{code}: címzett belelóg az alsó 15 mm-be");
            Assert.All(page.Items.OfType<TextPrimitive>().Where(x => x.ElementId == recipientId),
                x => Assert.True(x.Font.SizePt >= 10 - 1e-9, $"{code}: {x.Font.SizePt} pt"));
            Assert.All(page.Items.OfType<TextPrimitive>().Where(x => x.ElementId == recipientId),
                x => Assert.Equal("Arial", x.Font.Family));
        }
    }

    [Fact]
    public void GuidesNeverPrint()
    {
        var t = BuiltInTemplates.Envelope(EnvelopeSizes.Find("C5")!);
        var preview = Render(t, layers: RenderLayers.Preview);
        var print = Render(t, layers: RenderLayers.Print);
        Assert.Contains(preview.Pages[0].Items, i => i.IsGuide);
        Assert.DoesNotContain(print.Pages[0].Items, i => i.IsGuide);
        Assert.DoesNotContain(print.Pages[0].Items, i => !i.Printable);
    }

    [Fact]
    public void PreviewAndPrintShareGeometry()
    {
        var t = BuiltInTemplates.Envelope(EnvelopeSizes.Find("C5")!);
        var preview = Render(t, layers: RenderLayers.Preview).Pages[0];
        var print = Render(t, layers: RenderLayers.Print).Pages[0];
        var a = preview.Items.OfType<TextPrimitive>().Where(x => x.Printable && !x.IsGuide).ToList();
        var b = print.Items.OfType<TextPrimitive>().ToList();
        Assert.Equal(b.Count, a.Count);
        for (var i = 0; i < a.Count; i++)
        {
            Assert.Equal(b[i].Text, a[i].Text);
            Assert.Equal(b[i].X, a[i].X, 9);
            Assert.Equal(b[i].BaselineY, a[i].BaselineY, 9);
        }
    }

    [Fact]
    public void BarcodeOnlyWhenAllowed()
    {
        var t = BuiltInTemplates.Envelope(EnvelopeSizes.Find("C5")!);
        var s = Samples.Shipment();
        s.TrackingNumber = Samples.DomesticId("RL", "000000001");
        var data = DocumentDataBuilder.Build(s, new DocumentOptions { BarcodeAllowed = false });
        var off = Engine.Layout(t, data, new LayoutOptions { Layers = RenderLayers.Print });
        var dataOn = DocumentDataBuilder.Build(s, new DocumentOptions { BarcodeAllowed = true });
        var on = Engine.Layout(t, dataOn, new LayoutOptions { Layers = RenderLayers.Print });
        var bc = t.Pages[0].Elements.FirstOrDefault(e => e.Type == ElementType.Barcode);
        Assert.NotNull(bc);
        Assert.False(off.Pages[0].ElementBounds.ContainsKey(bc!.Id));
        Assert.True(on.Pages[0].ElementBounds.ContainsKey(bc.Id));
    }

    [Fact]
    public void Code128RoundTripStructure()
    {
        var modules = Code128.Modules("RL1234000000017", 0);
        Assert.True(modules.Length > 50);
        // Code 128 stop-minta 2331112 (13 modul) a végén.
        Assert.Equal(new[] { true, true, false, false, false, true, true, true, false, true, false, true, true }, modules.TakeLast(13).ToArray());
    }

    [Fact]
    public void PdfPageSizeEqualsDocumentSize()
    {
        using var tmp = new TempDir();
        var docs = new[]
        {
            BuiltInTemplates.Envelope(EnvelopeSizes.Find("DL")!),
            BuiltInTemplates.Envelope(EnvelopeSizes.Find("C4")!),
            BuiltInTemplates.PostingReceipt(),
            BuiltInTemplates.Cn07(),
            BuiltInTemplates.AddressLabel(70, 36, "lbl", "Etikett"),
        };
        var pages = docs.SelectMany(t => Render(t, layers: RenderLayers.Print).Pages).ToList();
        var path = tmp.File("mixed.pdf");
        new PdfRenderer().Save(pages.Select(p => new PdfRenderer.PageRequest(p, RenderLayers.Print)), path);
        Assert.Equal(pages.Count, PdfPageInfo.PageCount(path));
        for (var i = 0; i < pages.Count; i++)
        {
            var size = PdfPageInfo.GetPageSizeMm(path, i);
            Assert.Equal(pages[i].Size.Width, size.Width, 1);
            Assert.Equal(pages[i].Size.Height, size.Height, 1);
        }
    }

    [Fact]
    public async Task SimulatedPrintWritesExactSizeWithRotationAndCalibration()
    {
        using var tmp = new TempDir();
        var backend = new SimulatedPrintBackend(tmp.Path);
        var t = BuiltInTemplates.Envelope(EnvelopeSizes.Find("DL")!);
        var page = Render(t, layers: RenderLayers.Print).Pages[0];
        var profile = XeroxVersaLinkC7125.EnvelopeProfile(SimulatedPrintBackend.PrinterName);
        profile.RotationDeg = 90;
        var req = new PrintJobRequest { Profile = profile, LogicalSize = t.Size, Calibration = new CalibrationProfile { OffsetXMm = 1 } };
        req.Pages.Add(new PrintJobPage { Page = page });
        var result = await RunSta(() => backend.PrintAsync(req));
        Assert.Equal(PrintOutcome.Simulated, result.Outcome);
        var pdf = result.OutputFile!;
        var size = PdfPageInfo.GetPageSizeMm(pdf, 0);
        Assert.Equal(t.Size.Height, size.Width, 1);
        Assert.Equal(t.Size.Width, size.Height, 1);
        var xps = Path.ChangeExtension(pdf, ".xps");
        var xpsSizes = RunStaSync(() => PrintDocumentBuilder.ReadXpsPageSizes(xps));
        Assert.Equal(size.Width, xpsSizes[0].Width, 1);
        Assert.Equal(size.Height, xpsSizes[0].Height, 1);
    }

    [Fact]
    public async Task SimulatedPrintErrorIsReported()
    {
        using var tmp = new TempDir();
        var backend = new SimulatedPrintBackend(tmp.Path) { FailNextWith = "Papírelakadás (szimulált)" };
        var t = BuiltInTemplates.Envelope(EnvelopeSizes.Find("DL")!);
        var req = new PrintJobRequest { Profile = XeroxVersaLinkC7125.EnvelopeProfile(), LogicalSize = t.Size };
        req.Pages.Add(new PrintJobPage { Page = Render(t, layers: RenderLayers.Print).Pages[0] });
        var r = await RunSta(() => backend.PrintAsync(req));
        Assert.Equal(PrintOutcome.Failed, r.Outcome);
        Assert.Contains("Papírelakadás", r.Message);
    }

    [Fact]
    public void XeroxWarnsForC4AndAcceptsC5InBypass()
    {
        var bypass = XeroxVersaLinkC7125.EnvelopeProfile();
        var c4 = PaperCompatibility.Check(EnvelopeSizes.Find("C4")!.Landscape, bypass, null, "C4");
        Assert.Contains(c4, i => i.Severity >= Severity.Warning);
        var c5 = PaperCompatibility.Check(EnvelopeSizes.Find("C5")!.Landscape, bypass, null, "C5");
        Assert.DoesNotContain(c5, i => i.Severity == Severity.Error);
        var tooSmall = PaperCompatibility.Check(new SizeMm(81, 114), bypass, null);
        Assert.Contains(tooSmall, i => i.Severity >= Severity.Warning);
    }

    [Fact]
    public void ImageableAreaWarningForContentAtEdge()
    {
        var issues = PaperCompatibility.CheckImageableArea(new[] { new RectMm(1, 50, 20, 10) }, new SizeMm(220, 110), 4, 2, FeedEdge.ShortEdge, true);
        Assert.NotEmpty(issues);
        Assert.Empty(PaperCompatibility.CheckImageableArea(new[] { new RectMm(20, 20, 20, 10) }, new SizeMm(220, 110), 4, 2, FeedEdge.ShortEdge, true));
    }

    [Fact]
    public void OfficialPostingReceiptBackgroundWhenAvailable()
    {
        var pdf = Path.Combine(FormsDir, BuiltInTemplates.PostingReceiptFile);
        if (!File.Exists(pdf)) return; // hivatalos PDF nélkül kihagyva
        var doc = Render(BuiltInTemplates.PostingReceipt(), layers: RenderLayers.PrintWithBackground, backs: true);
        Assert.Equal(2, doc.Pages.Count);
        Assert.All(doc.Pages, p => Assert.Contains(p.Items, i => i is BackgroundPrimitive));
        using var tmp = new TempDir();
        var outPdf = tmp.File("full.pdf");
        new PdfRenderer().Save(doc, RenderLayers.PrintWithBackground, outPdf);
        var size = PdfPageInfo.GetPageSizeMm(outPdf, 0);
        Assert.Equal(165.13, size.Width, 1);
        Assert.Equal(119.0, size.Height, 1);
    }

    internal static Task<T> RunSta<T>(Func<Task<T>> f)
    {
        var tcs = new TaskCompletionSource<T>();
        var th = new Thread(() =>
        {
            try
            {
                var ctx = new System.Windows.Threading.DispatcherSynchronizationContext();
                SynchronizationContext.SetSynchronizationContext(ctx);
                var task = f();
                var frame = new System.Windows.Threading.DispatcherFrame();
                task.ContinueWith(_ => frame.Continue = false, TaskScheduler.Default);
                System.Windows.Threading.Dispatcher.PushFrame(frame);
                if (task.IsFaulted) tcs.SetException(task.Exception!.InnerExceptions);
                else tcs.SetResult(task.Result);
            }
            catch (Exception ex) { tcs.SetException(ex); }
        });
        th.SetApartmentState(ApartmentState.STA);
        th.IsBackground = true;
        th.Start();
        return tcs.Task.WaitAsync(TimeSpan.FromMinutes(2));
    }

    internal static T RunStaSync<T>(Func<T> f) => RunSta(() => Task.FromResult(f())).GetAwaiter().GetResult();
}

/// <summary>Kézi vizuális ellenőrzéshez: POSTAPRINT_DUMP_DIR esetén minden beépített sablont PDF-be ír.</summary>
public class VisualDump
{
    [Fact]
    public void DumpAllTemplates()
    {
        var dir = Environment.GetEnvironmentVariable("POSTAPRINT_DUMP_DIR");
        if (string.IsNullOrEmpty(dir)) return;
        Directory.CreateDirectory(dir);
        var forms = Environment.GetEnvironmentVariable("POSTAPRINT_FORMS_DIR") is { Length: > 0 } fd ? fd : Path.Combine(AppContext.BaseDirectory, "BeepitettNyomtatvanyok");
        var s = Samples.Shipment(ShipmentKind.RegisteredReturnReceipt, ServiceRules.ServicesFor(ShipmentKind.RegisteredReturnReceipt));
        s.TrackingNumber = Samples.DomesticId("RL", "000000123");
        s.FileNumber = "IKT-2026/123";
        var data = DocumentDataBuilder.Build(s, new DocumentOptions { BarcodeAllowed = true }, new DateTime(2026, 12, 4));
        foreach (var layers in new[] { RenderLayers.Preview, RenderLayers.PrintWithBackground })
        {
            var pages = BuiltInTemplates.All()
                .Concat(new[] { BuiltInTemplates.CalibrationPage(new PostaPrint.Core.Geometry.SizeMm(210, 297)) })
                .SelectMany(t => LayoutEngine.Default.Layout(t, data, new LayoutOptions { Layers = layers, IncludeBackSides = true, OfficialFormsDirectory = forms }).Pages)
                .Select(p => new PdfRenderer.PageRequest(p, layers));
            new PdfRenderer().Save(pages, Path.Combine(dir, $"minden_{layers}.pdf".Replace(", ", "_")));
        }
    }
}

public class LabelSheetTests
{
    [Fact]
    public void ComposeSkipsUsedSlotsAndPaginates()
    {
        var spec = LabelSheetSpec.Presets[0];
        var t = BuiltInTemplates.AddressLabel(70, 36, "lbl", "Etikett");
        var data = DocumentDataBuilder.Build(Samples.Shipment());
        var label = LayoutEngine.Default.Layout(t, data, new LayoutOptions { Layers = RenderLayers.Print }).Pages[0];
        var labels = Enumerable.Repeat(label, 30).ToList();
        var pages = LabelSheetComposer.Compose(spec, labels, startSlot: 5, drawOutlines: false);
        Assert.Equal(2, pages.Count); // 24-5 = 19 az első lapon, 11 a másodikon
        Assert.Equal(19, pages[0].ElementBounds.Keys.Select(k => k.Split(':')[0]).Distinct().Count());
        var firstSlot = spec.SlotRect(5);
        var b = pages[0].ElementBounds.Where(kv => kv.Key.StartsWith("5:", StringComparison.Ordinal)).Select(kv => kv.Value).First();
        Assert.True(firstSlot.Inflate(0.01).Contains(b));
        Assert.DoesNotContain(spec.Validate(), i => i.Severity == Severity.Error);
    }

    [Fact]
    public void OversizedGridRejected()
    {
        var spec = new LabelSheetSpec { Columns = 4, Rows = 8, LabelWidth = 70 };
        Assert.Contains(spec.Validate(), i => i.Severity == Severity.Error);
    }
}

/// <summary>
/// Valós nyomtatóillesztő ellenőrzése NYOMTATÁS NÉLKÜL: csak a PrintTicket validálása
/// (MergeAndValidatePrintTicket). POSTAPRINT_TICKET_PRINTER = nyomtató neve, POSTAPRINT_TICKET_REPORT = jelentésfájl.
/// </summary>
public class PrintTicketValidation
{
    [Fact]
    public void ValidateTicketsAgainstInstalledDriver()
    {
        var name = Environment.GetEnvironmentVariable("POSTAPRINT_TICKET_PRINTER");
        var report = Environment.GetEnvironmentVariable("POSTAPRINT_TICKET_REPORT");
        if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(report)) return;
        var backend = new WindowsPrintBackend();
        var caps = backend.GetCapabilities(name);
        var bypass = caps.InputBins.FirstOrDefault(b => b.DisplayName.Contains("Bypass", StringComparison.OrdinalIgnoreCase) || b.DisplayName.Contains("Manual", StringComparison.OrdinalIgnoreCase));
        using var q = WindowsPrintBackend.FindQueue(name) ?? throw new InvalidOperationException("Nincs ilyen nyomtató: " + name);
        var lines = new List<string>
        {
            $"Nyomtató: {name}",
            $"Papírforrások: {string.Join(", ", caps.InputBins.Select(b => $"{b.DisplayName} [{b.Key}]"))}",
            $"Egyedi méret: {caps.SupportsCustomSize}; papírtípusok: {string.Join(", ", caps.MediaTypes)}",
        };
        var cases = new (string Title, PrintProfile Profile, PostaPrint.Core.Geometry.SizeMm Size)[]
        {
            ("Feladóvevény 165,13 × 119", XeroxVersaLinkC7125.PostingReceiptProfile(name), BuiltInTemplates.PostingReceipt().Size),
            ("CN 07 153 × 105,8", XeroxVersaLinkC7125.Cn07Profile(name), BuiltInTemplates.Cn07().Size),
            ("Boríték DL 220 × 110", XeroxVersaLinkC7125.EnvelopeProfile(name), EnvelopeSizes.Find("DL")!.Landscape),
            ("Boríték C5 229 × 162", XeroxVersaLinkC7125.EnvelopeProfile(name), EnvelopeSizes.Find("C5")!.Landscape),
            ("Boríték C6 162 × 114", XeroxVersaLinkC7125.EnvelopeProfile(name), EnvelopeSizes.Find("C6")!.Landscape),
        };
        foreach (var (title, profile, size) in cases)
        {
            if (bypass != null) { profile.InputBin = bypass.Key; profile.TrayDisplayName = bypass.DisplayName; }
            var req = new PrintJobRequest { Profile = profile, LogicalSize = size };
            var (ticket, warnings, accepted) = backend.BuildTicket(q, req);
            lines.Add($"{title}: elfogadott méret {accepted?.ToString() ?? "?"}; {(warnings.Count == 0 ? "figyelmeztetés nélkül" : string.Join(" | ", warnings))}");
            using var xs = ticket.GetXmlStream();
            var tx = System.Xml.Linq.XDocument.Load(xs);
            foreach (var el in tx.Descendants().Where(e => ((string?)e.Attribute("name"))?.Contains("PageMediaSize", StringComparison.Ordinal) == true && e.Name.LocalName is "Feature" or "ParameterInit"))
                lines.Add("    " + el.ToString(System.Xml.Linq.SaveOptions.DisableFormatting));
        }
        File.WriteAllLines(report, lines);
    }
}

public class PrintTicketXmlTests
{
    private static string Xml(System.Printing.PrintTicket t)
    {
        using var ms = t.GetXmlStream();
        return new StreamReader(ms).ReadToEnd();
    }

    [Fact]
    public void CustomMediaSizeUsesParametersInMicrons()
    {
        var t = WindowsPrintBackend.WithCustomMediaSize(new System.Printing.PrintTicket(), new PostaPrint.Core.Geometry.SizeMm(165.13, 119));
        var x = Xml(t);
        Assert.Contains("psk:CustomMediaSize", x);
        Assert.Contains(">165130<", x);
        Assert.Contains(">119000<", x);
    }

    [Fact]
    public void DeviceSpecificOptionsGetDistinctNamespacePrefixes()
    {
        var t = WindowsPrintBackend.WithFeatureOption(new System.Printing.PrintTicket(), "psk:PageMediaType", "{urn:pelda:ipp}EnvelopeMedia");
        t = WindowsPrintBackend.WithInputBin(t, "{urn:pelda:xerox}BypassAsManual");
        var doc = System.Xml.Linq.XDocument.Parse(Xml(t));
        var options = doc.Descendants().Where(e => e.Name.LocalName == "Option").Select(o => (string)o.Attribute("name")!).ToList();
        string Ns(string qname) => doc.Root!.GetNamespaceOfPrefix(qname.Split(':')[0])!.NamespaceName;
        var media = options.Single(o => o.EndsWith(":EnvelopeMedia", StringComparison.Ordinal));
        var bin = options.Single(o => o.EndsWith(":BypassAsManual", StringComparison.Ordinal));
        Assert.Equal("urn:pelda:ipp", Ns(media));
        Assert.Equal("urn:pelda:xerox", Ns(bin));
    }
}

/// <summary>A programmal szállított hivatalos nyomtatványok (a build tölti le a posta.hu-ról; internet nélkül kimarad).</summary>
public class BuiltInFormsTests
{
    [Fact]
    public void BuiltInFormsShipWithCorrectGeometry()
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "BeepitettNyomtatvanyok");
        if (!Directory.Exists(dir)) return; // offline build
        foreach (var f in PostaPrint.App.Services.OfficialForm.All)
        {
            var path = Path.Combine(dir, f.FileName);
            Assert.True(File.Exists(path), path);
            Assert.Empty(f.Verify(path));
        }
    }
}
