using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PostaPrint.Core.Geometry;

namespace PostaPrint.Rendering;

/// <summary>
/// Háttérképek raszterizálása (PDF: Windows.Data.Pdf, képek: WIC). Gyorsítótárazott, fagyasztott BitmapSource-okat ad.
/// </summary>
public sealed class BackgroundRasterCache
{
    public static BackgroundRasterCache Shared { get; } = new();

    private readonly ConcurrentDictionary<string, Task<BitmapSource?>> _cache = new();

    public event EventHandler? ImageReady;

    private static string Key(BackgroundPrimitive bg, RectMm? sourceRect, double dpi) =>
        FormattableString.Invariant($"{bg.Path}|{File.GetLastWriteTimeUtc(bg.Path).Ticks}|{bg.PageIndex}|{sourceRect}|{dpi:0}");

    /// <summary>Szinkron lekérdezés: ha még nincs kész, elindítja és null-t ad (az előnézet később frissül).</summary>
    public BitmapSource? TryGet(BackgroundPrimitive bg, RectMm? sourceRect, double dpi)
    {
        var task = _cache.GetOrAdd(Key(bg, sourceRect, dpi), _ => LoadAsync(bg, sourceRect, dpi, notify: true));
        return task.IsCompletedSuccessfully ? task.Result : null;
    }

    public Task<BitmapSource?> GetAsync(BackgroundPrimitive bg, RectMm? sourceRect, double dpi) =>
        _cache.GetOrAdd(Key(bg, sourceRect, dpi), _ => LoadAsync(bg, sourceRect, dpi, notify: false));

    public void Clear() => _cache.Clear();

    private async Task<BitmapSource?> LoadAsync(BackgroundPrimitive bg, RectMm? sourceRect, double dpi, bool notify)
    {
        try
        {
            var result = bg.IsPdf ? await RenderPdfAsync(bg.Path, bg.PageIndex, sourceRect, dpi).ConfigureAwait(false) : LoadImage(bg.Path);
            if (notify) ImageReady?.Invoke(this, EventArgs.Empty);
            return result;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static BitmapSource LoadImage(string path)
    {
        var bi = new BitmapImage();
        bi.BeginInit();
        bi.CacheOption = BitmapCacheOption.OnLoad;
        bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        bi.UriSource = new Uri(path, UriKind.Absolute);
        bi.EndInit();
        bi.Freeze();
        return bi;
    }

    /// <summary>PDF-oldal (vagy annak mm-ben megadott része) raszterizálása a megadott felbontással.</summary>
    public static async Task<BitmapSource> RenderPdfAsync(string path, int pageIndex, RectMm? sourceRect, double dpi)
    {
        var bytes = await File.ReadAllBytesAsync(path).ConfigureAwait(false);
        using var ms = new MemoryStream(bytes);
        var doc = await Windows.Data.Pdf.PdfDocument.LoadFromStreamAsync(ms.AsRandomAccessStream());
        using var page = doc.GetPage((uint)pageIndex);
        // A Windows.Data.Pdf DIP-ben (1/96 inch) adja a méretet.
        var opts = new Windows.Data.Pdf.PdfPageRenderOptions();
        var scale = dpi / 96.0;
        if (sourceRect is { } r)
        {
            opts.SourceRect = new Windows.Foundation.Rect(Units.MmToDip(r.X), Units.MmToDip(r.Y), Units.MmToDip(r.Width), Units.MmToDip(r.Height));
            opts.DestinationWidth = (uint)Math.Max(1, Math.Round(Units.MmToDip(r.Width) * scale));
            opts.DestinationHeight = (uint)Math.Max(1, Math.Round(Units.MmToDip(r.Height) * scale));
        }
        else
        {
            opts.DestinationWidth = (uint)Math.Max(1, Math.Round(page.Size.Width * scale));
            opts.DestinationHeight = (uint)Math.Max(1, Math.Round(page.Size.Height * scale));
        }
        opts.BackgroundColor = Windows.UI.Color.FromArgb(255, 255, 255, 255);
        using var stream = new Windows.Storage.Streams.InMemoryRandomAccessStream();
        await page.RenderToStreamAsync(stream, opts);
        using var net = stream.AsStreamForRead();
        var copy = new MemoryStream();
        await net.CopyToAsync(copy).ConfigureAwait(false);
        copy.Position = 0;
        var decoder = BitmapDecoder.Create(copy, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var frame = decoder.Frames[0];
        frame.Freeze();
        return frame;
    }
}

public sealed class WpfRenderOptions
{
    public RenderLayers Layers { get; init; } = RenderLayers.Preview;
    /// <summary>Háttér raszterizálási felbontása (előnézet: 150–200, nyomtatás: 300–600).</summary>
    public double BackgroundDpi { get; init; } = 200;
    /// <summary>Előre betöltött háttérképek (nyomtatáskor kötelező, mert ott nincs újrarajzolás).</summary>
    public IReadOnlyDictionary<BackgroundPrimitive, BitmapSource>? PreloadedBackgrounds { get; init; }
    public BackgroundRasterCache Cache { get; init; } = BackgroundRasterCache.Shared;
    /// <summary>Kijelölt elemek (szerkesztő) – kiemelt kerettel.</summary>
    public IReadOnlyCollection<string>? HighlightElements { get; init; }
}

/// <summary>
/// WPF-rajzoló: ugyanazt a megjelenítési listát rajzolja, mint a PDF-export. A rajzolás mm egységben
/// történik, egyetlen mm→DIP méretezéssel; így a képernyő és a nyomtató (XPS) azonos geometriát kap.
/// </summary>
public static class WpfRenderer
{
    private static readonly ConcurrentDictionary<string, BitmapSource> ImageCache = new();

    /// <summary>Az oldal rajzolása: <paramref name="pageToDevice"/> mm → cél (DIP) transzformáció.</summary>
    public static void Render(DrawingContext dc, RenderedPage page, Affine pageToDevice, WpfRenderOptions o)
    {
        dc.PushTransform(new MatrixTransform(ToMatrix(pageToDevice)));
        try
        {
            foreach (var item in page.Items)
            {
                if (!PdfRenderer.Include(item, o.Layers)) continue;
                var pushed = false;
                if (!item.Transform.IsIdentity)
                {
                    dc.PushTransform(new MatrixTransform(ToMatrix(item.Transform)));
                    pushed = true;
                }
                switch (item)
                {
                    case BackgroundPrimitive bg: DrawBackground(dc, bg, o); break;
                    case TextPrimitive t: DrawText(dc, t); break;
                    case LinePrimitive l:
                        dc.DrawLine(MakePen(l.Color, l.StrokeMm, l.Dashed), new Point(l.From.X, l.From.Y), new Point(l.To.X, l.To.Y));
                        break;
                    case RectPrimitive r:
                        dc.DrawRectangle(string.IsNullOrEmpty(r.FillColor) ? null : Brush(r.FillColor),
                            r.StrokeMm > 0 && !string.IsNullOrEmpty(r.StrokeColor) ? MakePen(r.StrokeColor, r.StrokeMm, r.Dashed) : null,
                            new Rect(r.Rect.X, r.Rect.Y, r.Rect.Width, r.Rect.Height));
                        break;
                    case ImagePrimitive im: DrawImage(dc, im); break;
                }
                if (pushed) dc.Pop();
            }
            if (o.HighlightElements is { Count: > 0 })
            {
                var pen = MakePen("#FF1565C0", 0.35, false);
                foreach (var id in o.HighlightElements)
                    if (page.ElementBounds.TryGetValue(id, out var b))
                        dc.DrawRectangle(null, pen, new Rect(b.X, b.Y, b.Width, b.Height));
            }
        }
        finally
        {
            dc.Pop();
        }
    }

    public static void DrawText(DrawingContext dc, TextPrimitive t)
    {
        var gt = GlyphTextMeasurer.Instance.GetGlyphTypeface(t.Font);
        var (glyphs, adv) = GlyphTextMeasurer.Instance.GetGlyphs(t.Text, gt);
        var em = t.Font.SizeMm;
        var advances = adv.Select(a => a * em).ToArray();
#pragma warning disable CS0618
        var run = new GlyphRun(gt, 0, false, em, 1.0f, glyphs, new Point(t.X, t.BaselineY), advances,
            null, null, null, null, null, null);
#pragma warning restore CS0618
        dc.DrawGlyphRun(Brush(t.Color), run);
    }

    private static void DrawImage(DrawingContext dc, ImagePrimitive im)
    {
        var src = ImageCache.GetOrAdd(im.Path + "|" + File.GetLastWriteTimeUtc(im.Path).Ticks, _ =>
        {
            var bi = new BitmapImage();
            bi.BeginInit();
            bi.CacheOption = BitmapCacheOption.OnLoad;
            bi.UriSource = new Uri(im.Path, UriKind.Absolute);
            bi.EndInit();
            bi.Freeze();
            return bi;
        });
        var iw = src.PixelWidth / (src.DpiX > 0 ? src.DpiX : 96);
        var ih = src.PixelHeight / (src.DpiY > 0 ? src.DpiY : 96);
        var s = Math.Min(im.Rect.Width / iw, im.Rect.Height / ih);
        var w = iw * s; var h = ih * s;
        dc.PushOpacity(im.Opacity);
        dc.DrawImage(src, new Rect(im.Rect.X + (im.Rect.Width - w) / 2, im.Rect.Y + (im.Rect.Height - h) / 2, w, h));
        dc.Pop();
    }

    private static void DrawBackground(DrawingContext dc, BackgroundPrimitive bg, WpfRenderOptions o)
    {
        BitmapSource? bmp = null;
        if (o.PreloadedBackgrounds != null && o.PreloadedBackgrounds.TryGetValue(bg, out var pre)) bmp = pre;
        var fast = bg.IsPdf && bg.IsPureTranslation;
        var srcRect = fast ? SourceRectFor(bg) : (RectMm?)null;
        bmp ??= o.Cache.TryGet(bg, srcRect, o.BackgroundDpi);
        dc.PushClip(new RectangleGeometry(new Rect(bg.Clip.X, bg.Clip.Y, bg.Clip.Width, bg.Clip.Height)));
        dc.PushOpacity(bg.Opacity);
        if (bmp == null)
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(30, 128, 128, 128)), null,
                new Rect(bg.Clip.X, bg.Clip.Y, bg.Clip.Width, bg.Clip.Height));
        }
        else if (fast && srcRect is { } r)
        {
            // A kivágott terület a forrás r téglalapja; sablonkoordinátában az eltolással kerül a helyére.
            dc.DrawImage(bmp, new Rect(r.X + bg.Placement.OffsetX, r.Y + bg.Placement.OffsetY, r.Width, r.Height));
        }
        else
        {
            dc.PushTransform(new MatrixTransform(ToMatrix(bg.Placement)));
            dc.DrawImage(bmp, new Rect(0, 0, bg.SourceSize.Width, bg.SourceSize.Height));
            dc.Pop();
        }
        dc.Pop();
        dc.Pop();
    }

    /// <summary>Gyors útvonalnál a forrásoldal azon része, amely a sablonoldalra esik.</summary>
    public static RectMm? SourceRectFor(BackgroundPrimitive bg)
    {
        var r = new RectMm(bg.Clip.X - bg.Placement.OffsetX, bg.Clip.Y - bg.Placement.OffsetY, bg.Clip.Width, bg.Clip.Height);
        return r.Intersect(new RectMm(0, 0, bg.SourceSize.Width, bg.SourceSize.Height));
    }

    /// <summary>Nyomtatás előtt a hátterek előtöltése (a nyomtatás nem várhat újrarajzolásra).</summary>
    public static async Task<Dictionary<BackgroundPrimitive, BitmapSource>> PreloadBackgroundsAsync(
        IEnumerable<RenderedPage> pages, double dpi, BackgroundRasterCache? cache = null)
    {
        cache ??= BackgroundRasterCache.Shared;
        var dict = new Dictionary<BackgroundPrimitive, BitmapSource>();
        foreach (var bg in pages.SelectMany(p => p.Items).OfType<BackgroundPrimitive>())
        {
            var fast = bg.IsPdf && bg.IsPureTranslation;
            var bmp = await cache.GetAsync(bg, fast ? SourceRectFor(bg) : null, dpi).ConfigureAwait(false);
            if (bmp != null) dict[bg] = bmp;
        }
        return dict;
    }

    public static Matrix ToMatrix(Affine a) => new(a.M11, a.M12, a.M21, a.M22, a.OffsetX, a.OffsetY);

    private static readonly ConcurrentDictionary<string, SolidColorBrush> Brushes = new();

    public static SolidColorBrush Brush(string color) => Brushes.GetOrAdd(color ?? "", c =>
    {
        Color col;
        try { col = (Color)ColorConverter.ConvertFromString(string.IsNullOrWhiteSpace(c) ? "#000000" : c); }
        catch (FormatException) { col = Colors.Black; }
        var b = new SolidColorBrush(col);
        b.Freeze();
        return b;
    });

    private static Pen MakePen(string color, double widthMm, bool dashed)
    {
        var p = new Pen(Brush(color), Math.Max(0.05, widthMm));
        if (dashed) p.DashStyle = new DashStyle(new double[] { 4, 3 }, 0);
        p.Freeze();
        return p;
    }

    /// <summary>Oldal rajzolása egy DrawingVisualba adott méretaránnyal (DIP/mm).</summary>
    public static DrawingVisual ToVisual(RenderedPage page, double dipPerMm, WpfRenderOptions o, Affine? extraMm = null)
    {
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            var t = (extraMm ?? Affine.Identity).Then(Affine.Scaling(dipPerMm, dipPerMm));
            Render(dc, page, t, o);
        }
        return dv;
    }
}
