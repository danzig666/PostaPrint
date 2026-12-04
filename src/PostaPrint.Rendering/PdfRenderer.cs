using System.Collections.Concurrent;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;
using PostaPrint.Core.Geometry;

namespace PostaPrint.Rendering;

public static class PdfPageInfo
{
    private static readonly ConcurrentDictionary<(string, int, DateTime), SizeMm> Cache = new();

    public static SizeMm GetPageSizeMm(string path, int pageIndex)
    {
        var key = (path, pageIndex, File.GetLastWriteTimeUtc(path));
        return Cache.GetOrAdd(key, k =>
        {
            using var doc = PdfReader.Open(k.Item1, PdfDocumentOpenMode.Import);
            if (k.Item2 < 0 || k.Item2 >= doc.PageCount)
                throw new InvalidDataException($"A PDF-ben nincs {k.Item2 + 1}. oldal.");
            var p = doc.Pages[k.Item2];
            var mb = p.MediaBox;
            return new SizeMm(Units.PtToMm(mb.Width), Units.PtToMm(mb.Height));
        });
    }

    public static int PageCount(string path)
    {
        using var doc = PdfReader.Open(path, PdfDocumentOpenMode.Import);
        return doc.PageCount;
    }

    /// <summary>TrimBox (ha van) mm-ben, a MediaBox bal felső sarkától mérve.</summary>
    public static RectMm? GetTrimBoxMm(string path, int pageIndex)
    {
        using var doc = PdfReader.Open(path, PdfDocumentOpenMode.Import);
        var p = doc.Pages[pageIndex];
        var tb = p.TrimBox;
        var mb = p.MediaBox;
        if (tb.IsZero || (Math.Abs(tb.Width - mb.Width) < 0.01 && Math.Abs(tb.Height - mb.Height) < 0.01)) return null;
        var topY = mb.Y2 - tb.Y2;
        return new RectMm(Units.PtToMm(tb.X1 - mb.X1), Units.PtToMm(topY), Units.PtToMm(tb.Width), Units.PtToMm(tb.Height));
    }
}

/// <summary>
/// PDF-export PDFsharp-pal. A PDF oldalmérete pontosan a dokumentum fizikai mérete; a hivatalos
/// nyomtatvány-háttér vektorosan (XPdfForm) kerül be.
/// </summary>
public sealed class PdfRenderer
{
    static PdfRenderer()
    {
        if (OperatingSystem.IsWindows()) GlobalFontSettings.UseWindowsFontsUnderWindows = true;
    }

    public static void EnsureInitialized() { }

    public sealed record PageRequest(RenderedPage Page, RenderLayers Layers, Affine? Extra = null);

    public void Save(IEnumerable<PageRequest> pages, string path, string title = "PostaPrint")
    {
        using var doc = new PdfDocument();
        doc.Info.Title = title;
        doc.Info.Creator = "PostaPrint";
        var forms = new Dictionary<string, XPdfForm>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var req in pages) AddPage(doc, req, forms);
            if (doc.PageCount == 0) throw new InvalidOperationException("Nincs exportálható oldal.");
            var dir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var tmp = path + ".tmp";
            doc.Save(tmp);
            File.Move(tmp, path, true);
        }
        finally
        {
            foreach (var f in forms.Values) f.Dispose();
        }
    }

    public void Save(RenderedDocument rendered, RenderLayers layers, string path) =>
        Save(rendered.Pages.Select(p => new PageRequest(p, layers)), path, rendered.Template.Name);

    private static void AddPage(PdfDocument doc, PageRequest req, Dictionary<string, XPdfForm> forms)
    {
        var rp = req.Page;
        var page = doc.AddPage();
        page.Width = XUnit.FromMillimeter(rp.Size.Width);
        page.Height = XUnit.FromMillimeter(rp.Size.Height);
        using var g = XGraphics.FromPdfPage(page);
        // Pont → mm koordináta-rendszer.
        var k = Units.MmToPt(1);
        g.ScaleTransform(k, k);
        if (req.Extra is { } extra && !extra.IsIdentity) g.MultiplyTransform(ToX(extra));

        foreach (var item in rp.Items)
        {
            if (!Include(item, req.Layers)) continue;
            var state = g.Save();
            if (!item.Transform.IsIdentity) g.MultiplyTransform(ToX(item.Transform));
            switch (item)
            {
                case BackgroundPrimitive bg:
                    DrawBackground(g, bg, forms);
                    break;
                case TextPrimitive t:
                {
                    var font = new XFont(t.Font.Family, t.Font.SizeMm,
                        (t.Font.Bold ? XFontStyleEx.Bold : XFontStyleEx.Regular) | (t.Font.Italic ? XFontStyleEx.Italic : 0));
                    g.DrawString(t.Text, font, new XSolidBrush(ParseColor(t.Color)), new XPoint(t.X, t.BaselineY), XStringFormats.BaseLineLeft);
                    break;
                }
                case LinePrimitive l:
                {
                    var pen = new XPen(ParseColor(l.Color), Math.Max(0.05, l.StrokeMm));
                    if (l.Dashed) pen.DashStyle = XDashStyle.Dash;
                    g.DrawLine(pen, l.From.X, l.From.Y, l.To.X, l.To.Y);
                    break;
                }
                case RectPrimitive r:
                {
                    XPen? pen = r.StrokeMm > 0 && !string.IsNullOrEmpty(r.StrokeColor) ? new XPen(ParseColor(r.StrokeColor), r.StrokeMm) : null;
                    if (pen != null && r.Dashed) pen.DashStyle = XDashStyle.Dash;
                    XBrush? brush = string.IsNullOrEmpty(r.FillColor) ? null : new XSolidBrush(ParseColor(r.FillColor));
                    if (pen != null && brush != null) g.DrawRectangle(pen, brush, r.Rect.X, r.Rect.Y, r.Rect.Width, r.Rect.Height);
                    else if (brush != null) g.DrawRectangle(brush, r.Rect.X, r.Rect.Y, r.Rect.Width, r.Rect.Height);
                    else if (pen != null) g.DrawRectangle(pen, r.Rect.X, r.Rect.Y, r.Rect.Width, r.Rect.Height);
                    break;
                }
                case ImagePrimitive im:
                {
                    using var img = XImage.FromFile(im.Path);
                    DrawImageUniform(g, img, im.Rect);
                    break;
                }
            }
            g.Restore(state);
        }
    }

    public static bool Include(Primitive p, RenderLayers layers)
    {
        if (p.IsGuide) return layers.HasFlag(RenderLayers.Guides);
        if (p.IsBackground) return layers.HasFlag(RenderLayers.Background);
        if (!p.Printable && !layers.HasFlag(RenderLayers.NonPrintable)) return false;
        return layers.HasFlag(RenderLayers.Content);
    }

    private static void DrawImageUniform(XGraphics g, XImage img, RectMm rect)
    {
        var iw = img.PointWidth; var ih = img.PointHeight;
        if (iw <= 0 || ih <= 0) return;
        var s = Math.Min(rect.Width / iw, rect.Height / ih);
        var w = iw * s; var h = ih * s;
        g.DrawImage(img, rect.X + (rect.Width - w) / 2, rect.Y + (rect.Height - h) / 2, w, h);
    }

    private static void DrawBackground(XGraphics g, BackgroundPrimitive bg, Dictionary<string, XPdfForm> forms)
    {
        g.IntersectClip(new XRect(bg.Clip.X, bg.Clip.Y, bg.Clip.Width, bg.Clip.Height));
        g.MultiplyTransform(ToX(bg.Placement));
        if (bg.IsPdf)
        {
            if (!forms.TryGetValue(bg.Path, out var form))
            {
                form = XPdfForm.FromFile(bg.Path);
                forms[bg.Path] = form;
            }
            form.PageNumber = bg.PageIndex + 1;
            g.DrawImage(form, 0, 0, bg.SourceSize.Width, bg.SourceSize.Height);
        }
        else
        {
            using var img = XImage.FromFile(bg.Path);
            g.DrawImage(img, 0, 0, bg.SourceSize.Width, bg.SourceSize.Height);
        }
    }

    // A PDFsharp XMatrix sorvektoros konvenciót használ, mint az Affine.
    private static XMatrix ToX(Affine a) => new(a.M11, a.M12, a.M21, a.M22, a.OffsetX, a.OffsetY);

    public static XColor ParseColor(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return XColors.Black;
        var h = s.Trim().TrimStart('#');
        try
        {
            if (h.Length == 6)
                return XColor.FromArgb(Convert.ToInt32(h[..2], 16), Convert.ToInt32(h[2..4], 16), Convert.ToInt32(h[4..6], 16));
            if (h.Length == 8)
                return XColor.FromArgb(Convert.ToInt32(h[..2], 16), Convert.ToInt32(h[2..4], 16), Convert.ToInt32(h[4..6], 16), Convert.ToInt32(h[6..8], 16));
        }
        catch (FormatException) { }
        return XColors.Black;
    }
}
