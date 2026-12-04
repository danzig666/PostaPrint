using PostaPrint.Core.Geometry;
using PostaPrint.Core.Model;
using PostaPrint.Templates;

namespace PostaPrint.Rendering;

public sealed class LayoutOptions
{
    public RenderLayers Layers { get; init; } = RenderLayers.Preview;
    /// <summary>Hátlap(ok) is (teljes nyomtatvány üres papírra).</summary>
    public bool IncludeBackSides { get; init; }
    /// <summary>A sablon könyvtára (relatív háttér- és képútvonalakhoz).</summary>
    public string TemplateDirectory { get; init; } = "";
    /// <summary>További könyvtár, ahol a letöltött hivatalos PDF-eket keressük.</summary>
    public string OfficialFormsDirectory { get; init; } = "";
    /// <summary>A programmal szállított (beépített) nyomtatványok mappája – utolsó tartalék, ha nincs saját letöltött példány.</summary>
    public string BuiltInFormsDirectory { get; init; } = "";
}

/// <summary>
/// Az egyetlen elrendezési lépés: sablon + adatok → mm-alapú megjelenítési lista.
/// Az előnézet, a PDF-export és a nyomtatás mind ezt rajzolja.
/// </summary>
public sealed class LayoutEngine(ITextMeasurer measurer)
{
    public static LayoutEngine Default { get; } = new(GlyphTextMeasurer.Instance);

    public ITextMeasurer Measurer => measurer;

    public RenderedDocument Layout(DocumentTemplate template, DocumentData data, LayoutOptions? options = null)
    {
        options ??= new LayoutOptions();
        var doc = new RenderedDocument { Template = template };
        foreach (var page in template.Pages)
        {
            if (page.IsBackSide && !options.IncludeBackSides) continue;
            doc.Pages.Add(LayoutPage(template, page, data, options));
        }
        return doc;
    }

    public RenderedPage LayoutPage(DocumentTemplate template, TemplatePage page, DocumentData data, LayoutOptions options)
    {
        var rp = new RenderedPage { Name = page.Name, Size = template.Size, IsBackSide = page.IsBackSide };
        var layers = options.Layers;

        if (layers.HasFlag(RenderLayers.Background) && page.Background is { } bg && !string.IsNullOrWhiteSpace(bg.File))
        {
            var path = ResolveBackground(bg.File, options);
            if (path != null)
                rp.Items.Add(BackgroundFor(bg, path, template.Size));
            else
                rp.Issues.Add(new LayoutIssue(Severity.Info, "", "Háttér", $"A háttérfájl nem található: {bg.File}. Töltse le vagy importálja a nyomtatványt."));
        }

        foreach (var e in page.Elements.OrderBy(x => x.ZIndex))
        {
            if (!e.Visible) continue;
            if (!e.Printable && !layers.HasFlag(RenderLayers.NonPrintable)) continue;
            if (!layers.HasFlag(RenderLayers.Content)) continue;
            bool show;
            try
            {
                show = ConditionEvaluator.Evaluate(e.Condition, data);
            }
            catch (ConditionSyntaxException ex)
            {
                rp.Issues.Add(new LayoutIssue(Severity.Error, e.Id, e.Name, "Hibás feltétel: " + ex.Message));
                show = false;
            }
            if (!show) continue;
            LayoutElement(rp, e, data, options);
        }

        if (layers.HasFlag(RenderLayers.Guides))
        {
            foreach (var z in template.Zones) AddZone(rp, z);
        }
        return rp;
    }

    public static string? ResolveBackground(string file, LayoutOptions o)
    {
        if (Path.IsPathRooted(file)) return File.Exists(file) ? file : null;
        foreach (var dir in new[] { o.TemplateDirectory, o.OfficialFormsDirectory, o.BuiltInFormsDirectory })
        {
            if (string.IsNullOrEmpty(dir)) continue;
            var p = Path.Combine(dir, file);
            if (File.Exists(p)) return p;
        }
        return null;
    }

    public static BackgroundPrimitive BackgroundFor(BackgroundSpec bg, string path, SizeMm templateSize)
    {
        var isPdf = path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase);
        var source = isPdf ? PdfPageInfo.GetPageSizeMm(path, bg.PageIndex) : new SizeMm(bg.SourceWidthMm, bg.SourceHeightMm);
        return new BackgroundPrimitive
        {
            Path = path,
            PageIndex = bg.PageIndex,
            IsPdf = isPdf,
            SourceSize = source,
            Placement = BackgroundPlacement(bg, source),
            Clip = new RectMm(0, 0, templateSize.Width, templateSize.Height),
            Opacity = Math.Clamp(bg.Opacity, 0.05, 1.0),
            IsBackground = true,
        };
    }

    /// <summary>Forrás mm → sablon mm: elforgatás (0/90/180/270), ferdeségkorrekció, kivágás, méretarány.</summary>
    public static Affine BackgroundPlacement(BackgroundSpec bg, SizeMm source)
    {
        var rot = PageRotation.Normalize(bg.RotationDeg);
        var rotated = PageRotation.RotatedSize(source, rot);
        var t = PageRotation.LogicalToPhysical(source, rot);
        if (Math.Abs(bg.SkewDeg) > 1e-9)
            t = t.Then(Affine.Rotation(bg.SkewDeg, new PointMm(rotated.Width / 2, rotated.Height / 2)));
        t = t.Then(Affine.Translation(-bg.CropX, -bg.CropY));
        if (Math.Abs(bg.Scale - 1) > 1e-12 && bg.Scale > 0) t = t.Then(Affine.Scaling(bg.Scale, bg.Scale));
        return t;
    }

    private void LayoutElement(RenderedPage rp, TemplateElement e, DocumentData data, LayoutOptions options)
    {
        var transform = Math.Abs(e.Rotation) > 1e-9 ? Affine.Rotation(e.Rotation, new PointMm(e.X, e.Y)) : Affine.Identity;
        var bounds = e.Bounds;
        rp.ElementBounds[e.Id] = transform.TransformBounds(bounds);

        switch (e.Type)
        {
            case ElementType.StaticText:
            case ElementType.FieldText:
            case ElementType.MultilineText:
            case ElementType.TrackingId:
                LayoutText(rp, e, data.TextFor(e), transform);
                break;
            case ElementType.CheckBox:
                if (e.DrawFrame)
                    rp.Items.Add(new RectPrimitive { ElementId = e.Id, Rect = bounds, StrokeMm = e.StrokeWidth, StrokeColor = e.Color, Transform = transform, Printable = e.Printable });
                if (data.Flag(e.Binding)) AddMark(rp, e, transform);
                break;
            case ElementType.Mark:
                AddMark(rp, e, transform);
                break;
            case ElementType.Line:
                rp.Items.Add(new LinePrimitive
                {
                    ElementId = e.Id, From = new PointMm(e.X, e.Y), To = new PointMm(e.X + e.Width, e.Y + e.Height),
                    StrokeMm = e.StrokeWidth, Color = e.Color, Transform = transform, Printable = e.Printable,
                });
                break;
            case ElementType.Rectangle:
                rp.Items.Add(new RectPrimitive
                {
                    ElementId = e.Id, Rect = bounds, StrokeMm = e.StrokeWidth, StrokeColor = e.Color,
                    FillColor = e.FillColor, Transform = transform, Printable = e.Printable,
                });
                break;
            case ElementType.Image:
            case ElementType.Logo:
            {
                var path = e.Type == ElementType.Logo ? data[string.IsNullOrEmpty(e.Binding) ? "sender.logo" : e.Binding] : e.ImagePath;
                if (string.IsNullOrWhiteSpace(path)) break;
                if (!Path.IsPathRooted(path) && !string.IsNullOrEmpty(options.TemplateDirectory))
                    path = Path.Combine(options.TemplateDirectory, path);
                if (!File.Exists(path))
                {
                    rp.Issues.Add(new LayoutIssue(Severity.Warning, e.Id, e.Name, $"A kép nem található: {path}"));
                    break;
                }
                rp.Items.Add(new ImagePrimitive { ElementId = e.Id, Rect = bounds, Path = path, Transform = transform, Printable = e.Printable });
                break;
            }
            case ElementType.Barcode:
                LayoutBarcode(rp, e, data, transform);
                break;
        }
    }

    private static void AddMark(RenderedPage rp, TemplateElement e, Affine transform)
    {
        var inset = Math.Min(e.Width, e.Height) * 0.15;
        var r = new RectMm(e.X + inset, e.Y + inset, e.Width - 2 * inset, e.Height - 2 * inset);
        var sw = Math.Max(0.2, e.StrokeWidth);
        if (e.MarkStyle == MarkStyle.Cross)
        {
            rp.Items.Add(new LinePrimitive { ElementId = e.Id, From = new(r.X, r.Y), To = new(r.Right, r.Bottom), StrokeMm = sw, Color = e.Color, Transform = transform, Printable = e.Printable });
            rp.Items.Add(new LinePrimitive { ElementId = e.Id, From = new(r.Right, r.Y), To = new(r.X, r.Bottom), StrokeMm = sw, Color = e.Color, Transform = transform, Printable = e.Printable });
        }
        else
        {
            var p1 = new PointMm(r.X, r.Y + r.Height * 0.55);
            var p2 = new PointMm(r.X + r.Width * 0.38, r.Bottom);
            var p3 = new PointMm(r.Right, r.Y);
            rp.Items.Add(new LinePrimitive { ElementId = e.Id, From = p1, To = p2, StrokeMm = sw, Color = e.Color, Transform = transform, Printable = e.Printable });
            rp.Items.Add(new LinePrimitive { ElementId = e.Id, From = p2, To = p3, StrokeMm = sw, Color = e.Color, Transform = transform, Printable = e.Printable });
        }
    }

    private void LayoutBarcode(RenderedPage rp, TemplateElement e, DocumentData data, Affine transform)
    {
        if (!data.Flag("option.barcodeAllowed"))
        {
            rp.Issues.Add(new LayoutIssue(Severity.Info, e.Id, e.Name, "Saját vonalkód nyomtatása nincs engedélyezve (Beállítások → Postai azonosítók)."));
            return;
        }
        var value = data.TextFor(e).Trim();
        if (value.Length == 0) return;
        bool[] modules;
        try
        {
            modules = Code128.Modules(value);
        }
        catch (ArgumentException ex)
        {
            rp.Issues.Add(new LayoutIssue(Severity.Error, e.Id, e.Name, ex.Message));
            return;
        }
        var mw = e.Width / modules.Length;
        if (mw < 0.19)
            rp.Issues.Add(new LayoutIssue(Severity.Warning, e.Id, e.Name, $"A vonalkód modulszélessége {mw:0.00} mm – túl keskeny lehet a leolvasáshoz."));
        var i = 0;
        while (i < modules.Length)
        {
            if (!modules[i]) { i++; continue; }
            var start = i;
            while (i < modules.Length && modules[i]) i++;
            rp.Items.Add(new RectPrimitive
            {
                ElementId = e.Id, Rect = new RectMm(e.X + start * mw, e.Y, (i - start) * mw, e.Height),
                StrokeMm = 0, FillColor = "#000000", StrokeColor = "", Transform = transform, Printable = e.Printable,
            });
        }
    }

    // ------------------------------------------------------------------ Szöveg

    public sealed record TextLayoutResult(IReadOnlyList<string> Lines, double FontSizePt, bool Overflow, bool Truncated);

    /// <summary>Tördelés és betűméret-választás (zsugorítással, ha engedélyezett).</summary>
    public TextLayoutResult FitText(string text, TemplateElement e)
    {
        var paragraphs = e.Type == ElementType.MultilineText
            ? text.Replace("\r", "").Split('\n')
            : new[] { text.Replace("\r", "").Replace('\n', ' ') };
        var size = e.FontSize;
        var min = e.MinFontSize > 0 ? Math.Min(e.MinFontSize, e.FontSize) : e.FontSize;
        while (true)
        {
            var font = new FontSpec(e.FontFamily, size, e.Bold, e.Italic);
            var lines = new List<string>();
            var tooWide = false;
            foreach (var p in paragraphs)
            {
                if (e.Wrap) lines.AddRange(Wrap(p, e.Width, font));
                else
                {
                    lines.Add(p);
                    if (measurer.MeasureWidthMm(p, font) > e.Width + 0.01) tooWide = true;
                }
            }
            while (lines.Count > 0 && lines[^1].Length == 0) lines.RemoveAt(lines.Count - 1);
            var lh = font.SizeMm * e.LineSpacing;
            var needed = lines.Count == 0 ? 0 : measurer.AscentMm(font) + (lines.Count - 1) * lh + measurer.DescentMm(font);
            var tooMany = e.MaxLines > 0 && lines.Count > e.MaxLines;
            var tooTall = needed > e.Height + 0.3 && !e.BaselineAtBottom;
            if (!(tooWide || tooMany || tooTall))
                return new TextLayoutResult(lines, size, false, false);
            if (size - 0.25 >= min - 1e-9)
            {
                size -= 0.25;
                continue;
            }
            var truncated = false;
            if (tooMany)
            {
                lines = lines.Take(e.MaxLines).ToList();
                truncated = true;
            }
            return new TextLayoutResult(lines, size, true, truncated);
        }
    }

    private void LayoutText(RenderedPage rp, TemplateElement e, string text, Affine transform)
    {
        text ??= "";
        if (text.Trim().Length == 0) return;
        if (e.MaxChars > 0 && text.Length > e.MaxChars)
            rp.Issues.Add(new LayoutIssue(Severity.Warning, e.Id, e.Name,
                $"A szöveg {text.Length} karakter, a nyomtatvány rovata legfeljebb {e.MaxChars} karaktert vár."));

        var fit = FitText(text, e);
        var font = new FontSpec(e.FontFamily, fit.FontSizePt, e.Bold, e.Italic);
        if (fit.Overflow)
            rp.Issues.Add(new LayoutIssue(fit.Truncated ? Severity.Error : Severity.Warning, e.Id, e.Name,
                fit.Truncated
                    ? $"A szöveg nem fér el ({e.MaxLines} sor): a további sorok nem kerülnek nyomtatásra."
                    : "A szöveg nem fér el teljesen a mezőben."));
        else if (fit.FontSizePt < e.FontSize - 1e-9)
            rp.Issues.Add(new LayoutIssue(Severity.Info, e.Id, e.Name, $"A betűméret {fit.FontSizePt:0.##} pt-ra csökkent, hogy a szöveg elférjen."));

        var lines = fit.Lines;
        if (lines.Count == 0) return;
        var lh = font.SizeMm * e.LineSpacing;
        var ascent = measurer.AscentMm(font);
        var descent = measurer.DescentMm(font);
        double firstBaseline;
        if (e.BaselineAtBottom)
            firstBaseline = e.Y + e.Height - e.BottomBaselineInset - (lines.Count - 1) * lh;
        else
        {
            var blockH = ascent + (lines.Count - 1) * lh + descent;
            firstBaseline = e.VAlign switch
            {
                VerticalAlign.Bottom => e.Y + e.Height - descent - (lines.Count - 1) * lh,
                VerticalAlign.Center => e.Y + (e.Height - blockH) / 2 + ascent,
                _ => e.Y + (e.BaselineOffset > 0 ? e.BaselineOffset : ascent),
            };
        }
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            if (line.Length == 0) continue;
            var w = measurer.MeasureWidthMm(line, font);
            var x = e.Align switch
            {
                TextAlign.Center => e.X + (e.Width - w) / 2,
                TextAlign.Right => e.X + e.Width - w,
                _ => e.X,
            };
            rp.Items.Add(new TextPrimitive
            {
                ElementId = e.Id, Text = line, X = x, BaselineY = firstBaseline + i * lh, WidthMm = w,
                Font = font, Color = e.Color, Transform = transform, Printable = e.Printable,
            });
        }
    }

    /// <summary>Szavankénti tördelés; a túl hosszú szót karakterenként töri.</summary>
    public List<string> Wrap(string paragraph, double width, FontSpec font)
    {
        var result = new List<string>();
        if (string.IsNullOrEmpty(paragraph)) { result.Add(""); return result; }
        var words = paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var current = "";
        foreach (var word in words)
        {
            var candidate = current.Length == 0 ? word : current + " " + word;
            if (measurer.MeasureWidthMm(candidate, font) <= width + 1e-6)
            {
                current = candidate;
                continue;
            }
            if (current.Length > 0) result.Add(current);
            if (measurer.MeasureWidthMm(word, font) <= width + 1e-6)
            {
                current = word;
                continue;
            }
            // Karakterenkénti törés.
            var piece = "";
            foreach (var ch in word)
            {
                if (measurer.MeasureWidthMm(piece + ch, font) > width + 1e-6 && piece.Length > 0)
                {
                    result.Add(piece);
                    piece = "";
                }
                piece += ch;
            }
            current = piece;
        }
        if (current.Length > 0) result.Add(current);
        return result;
    }

    private static void AddZone(RenderedPage rp, PostalZone z)
    {
        var color = z.Kind switch
        {
            ZoneKind.Recipient => "#1E88E5",
            ZoneKind.Sender => "#43A047",
            ZoneKind.Franking => "#FB8C00",
            ZoneKind.CodeBand or ZoneKind.SideBand => "#E53935",
            ZoneKind.PostalMarkings => "#8E24AA",
            ZoneKind.Window => "#00897B",
            ZoneKind.QuietZone => "#90A4AE",
            _ => "#757575",
        };
        var fill = z.Kind is ZoneKind.CodeBand or ZoneKind.SideBand ? "#22E53935" : "";
        rp.Items.Add(new RectPrimitive { Rect = z.Bounds, StrokeMm = 0.25, StrokeColor = color, FillColor = fill, Dashed = true, IsGuide = true, Printable = false });
        if (z.Kind != ZoneKind.QuietZone && z.Height > 3 && z.Width > 10)
            rp.Items.Add(new TextPrimitive
            {
                Text = z.Label, X = z.X + 1, BaselineY = z.Kind == ZoneKind.CodeBand ? z.Y + z.Height - 1.5 : z.Y + 3,
                Font = new FontSpec("Arial", 6), Color = color, IsGuide = true, Printable = false,
            });
    }
}
