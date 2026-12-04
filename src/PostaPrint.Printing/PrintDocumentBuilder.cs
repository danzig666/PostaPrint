using System.IO.Packaging;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Xps;
using System.Windows.Xps.Packaging;
using PostaPrint.Core.Geometry;
using PostaPrint.Rendering;

namespace PostaPrint.Printing;

/// <summary>FixedPage-en belüli vektoros rajz (a megjelenítési listából).</summary>
public sealed class DrawingElement : FrameworkElement
{
    private readonly Drawing _drawing;
    public DrawingElement(Drawing drawing) => _drawing = drawing;
    protected override void OnRender(DrawingContext dc) => dc.DrawDrawing(_drawing);
}

/// <summary>
/// A nyomtatandó FixedDocument összeállítása: logikai oldal → fizikai lap (forgatás) → kalibráció → DIP.
/// A WPF/XPS nyomtatás 96 DIP/inch egységben dolgozik, 100%-os méretaránnyal.
/// </summary>
public static class PrintDocumentBuilder
{
    public static SizeMm PhysicalSize(SizeMm logical, int rotationDeg) =>
        PageRotation.RotatedSize(logical, PageRotation.Normalize(rotationDeg));

    /// <summary>Logikai mm → fizikai lap mm, kalibrációval.</summary>
    public static Affine LogicalToSheet(SizeMm logical, int rotationDeg, PostaPrint.Core.Calibration.CalibrationProfile calibration)
    {
        var rot = PageRotation.Normalize(rotationDeg);
        var sheet = PageRotation.RotatedSize(logical, rot);
        return PageRotation.LogicalToPhysical(logical, rot).Then(calibration.ToTransform(sheet));
    }

    public static FixedDocument Build(PrintJobRequest req, IReadOnlyDictionary<BackgroundPrimitive, BitmapSource>? backgrounds)
    {
        var sheet = PhysicalSize(req.LogicalSize, req.Profile.RotationDeg);
        var wDip = Units.MmToDip(sheet.Width);
        var hDip = Units.MmToDip(sheet.Height);
        var doc = new FixedDocument();
        doc.DocumentPaginator.PageSize = new Size(wDip, hDip);
        var toSheet = LogicalToSheet(req.LogicalSize, req.Profile.RotationDeg, req.Calibration);
        var toDip = toSheet.Then(Affine.Scaling(Units.MmToDip(1), Units.MmToDip(1)));

        foreach (var p in req.Pages)
        {
            var layers = p.Layers;
            if (!req.PrintBackground) layers &= ~RenderLayers.Background;
            layers &= ~RenderLayers.Guides;
            var group = new DrawingGroup();
            using (var dc = group.Open())
            {
                WpfRenderer.Render(dc, p.Page, toDip, new WpfRenderOptions
                {
                    Layers = layers,
                    BackgroundDpi = req.BackgroundDpi,
                    PreloadedBackgrounds = backgrounds,
                });
            }
            group.ClipGeometry = new RectangleGeometry(new Rect(0, 0, wDip, hDip));
            group.Freeze();

            var fp = new FixedPage { Width = wDip, Height = hDip, Background = Brushes.Transparent };
            var el = new DrawingElement(group) { Width = wDip, Height = hDip };
            FixedPage.SetLeft(el, 0);
            FixedPage.SetTop(el, 0);
            fp.Children.Add(el);
            fp.Measure(new Size(wDip, hDip));
            fp.Arrange(new Rect(0, 0, wDip, hDip));
            fp.UpdateLayout();
            var pc = new PageContent();
            ((System.Windows.Markup.IAddChild)pc).AddChild(fp);
            doc.Pages.Add(pc);
        }
        return doc;
    }

    /// <summary>XPS-fájlba írás (szimulált nyomtatás, tesztek). Ugyanaz a FixedDocument, mint a nyomtatónál.</summary>
    public static void WriteXps(FixedDocument doc, string path)
    {
        if (File.Exists(path)) File.Delete(path);
        using var xps = new XpsDocument(path, FileAccess.ReadWrite, CompressionOption.Normal);
        var writer = XpsDocument.CreateXpsDocumentWriter(xps);
        writer.Write(doc);
    }

    /// <summary>XPS-fájl oldalméretei mm-ben (ellenőrzéshez).</summary>
    public static IReadOnlyList<SizeMm> ReadXpsPageSizes(string path)
    {
        using var xps = new XpsDocument(path, FileAccess.Read);
        var seq = xps.GetFixedDocumentSequence();
        var list = new List<SizeMm>();
        foreach (var docRef in seq.References)
        {
            var fd = docRef.GetDocument(false);
            foreach (var pc in fd.Pages)
            {
                var fp = pc.GetPageRoot(false);
                list.Add(new SizeMm(Units.DipToMm(fp.Width), Units.DipToMm(fp.Height)));
            }
        }
        return list;
    }
}
