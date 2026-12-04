using System.Globalization;
using System.Windows;
using System.Windows.Media;
using PostaPrint.Core.Calibration;
using PostaPrint.Core.Geometry;
using PostaPrint.Printing;

namespace PostaPrint.App.Controls;

/// <summary>
/// Grafikus adagolási útmutató: felülnézetben a tálca, benne a lap/boríték a nyomtatási iránynak
/// megfelelően, a bevezetési él nyíllal, a nyomtatandó oldal (fel/le) és a dokumentum tetejének jelölése.
/// A rajz a profil adataiból készül; a valós eszközön ellenőrizni kell.
/// </summary>
public sealed class FeedGuide : FrameworkElement
{
    public static readonly DependencyProperty FeedProperty = DependencyProperty.Register(nameof(Feed), typeof(FeedInstruction), typeof(FeedGuide),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty SheetSizeProperty = DependencyProperty.Register(nameof(SheetSize), typeof(SizeMm), typeof(FeedGuide),
        new FrameworkPropertyMetadata(new SizeMm(210, 297), FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty DocumentRotationProperty = DependencyProperty.Register(nameof(DocumentRotation), typeof(int), typeof(FeedGuide),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));

    public FeedInstruction? Feed { get => (FeedInstruction?)GetValue(FeedProperty); set => SetValue(FeedProperty, value); }
    /// <summary>A fizikai lap mérete (forgatás után), mm.</summary>
    public SizeMm SheetSize { get => (SizeMm)GetValue(SheetSizeProperty); set => SetValue(SheetSizeProperty, value); }
    /// <summary>A dokumentum elforgatása a lapon (fok) – a „teteje” jelöléshez.</summary>
    public int DocumentRotation { get => (int)GetValue(DocumentRotationProperty); set => SetValue(DocumentRotationProperty, value); }

    protected override Size MeasureOverride(Size availableSize) => new(Math.Min(availableSize.Width, 360), 230);

    protected override void OnRender(DrawingContext dc)
    {
        var f = Feed;
        var w = ActualWidth; var h = ActualHeight;
        var fg = (Brush?)TryFindResource("TextFillColorPrimaryBrush") ?? Brushes.Black;
        var penFg = new Pen(fg, 1.2);
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        FormattedText T(string s, double size, Brush? b = null, bool bold = false) =>
            new(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal), size, b ?? fg, dpi);

        if (f == null)
        {
            dc.DrawText(T("Nincs adagolási útmutató.", 12), new Point(4, 4));
            return;
        }

        // A nyomtató a rajz tetején van: a lap felfelé halad be.
        var printer = new Rect(20, 6, w - 40, 26);
        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(0x30, 0x80, 0x80, 0x80)), penFg, printer, 4, 4);
        var pt = T("NYOMTATÓ – ide húzza be a lapot", 11, null, true);
        dc.DrawText(pt, new Point(printer.X + (printer.Width - pt.Width) / 2, printer.Y + 5));

        // A bevezetett él a nyomtató felé néz. Rövid él előre → a lap hosszabb oldala függőleges.
        var s = SheetSize;
        var lead = f.LeadingEdge == FeedEdge.LongEdge ? Math.Max(s.Width, s.Height) : Math.Min(s.Width, s.Height);
        var depth = f.LeadingEdge == FeedEdge.LongEdge ? Math.Min(s.Width, s.Height) : Math.Max(s.Width, s.Height);
        var avail = new Size(w - 60, h - 80);
        var k = Math.Min(avail.Width / lead, avail.Height / depth);
        var pw = lead * k; var ph = depth * k;
        var paper = new Rect((w - pw) / 2, printer.Bottom + 34, pw, ph);

        // Tálca
        var tray = paper; tray.Inflate(10, 6);
        dc.DrawRoundedRectangle(null, new Pen(fg, 1) { DashStyle = DashStyles.Dash }, tray, 6, 6);
        var tt = T(f.Tray, 11);
        dc.DrawText(tt, new Point(tray.X, tray.Bottom + 2));

        var paperFill = f.PrintSideUp ? Brushes.White : new SolidColorBrush(Color.FromRgb(0xE0, 0xE0, 0xE0));
        dc.DrawRectangle(paperFill, new Pen(Brushes.DimGray, 1.2), paper);

        if (f.IsEnvelope && !string.IsNullOrEmpty(f.Flap))
        {
            // Fül jelölése szaggatott háromszöggel a hátsó oldalon.
            var flapPen = new Pen(Brushes.Gray, 1) { DashStyle = DashStyles.Dot };
            var tri = new StreamGeometry();
            using (var g = tri.Open())
            {
                var toLeft = f.Flap.Contains("bal", StringComparison.OrdinalIgnoreCase);
                var toRight = f.Flap.Contains("jobb", StringComparison.OrdinalIgnoreCase);
                if (toLeft) { g.BeginFigure(paper.TopLeft, false, false); g.LineTo(new Point(paper.X + Math.Min(pw, ph) * 0.35, paper.Y + ph / 2), true, false); g.LineTo(paper.BottomLeft, true, false); }
                else if (toRight) { g.BeginFigure(paper.TopRight, false, false); g.LineTo(new Point(paper.Right - Math.Min(pw, ph) * 0.35, paper.Y + ph / 2), true, false); g.LineTo(paper.BottomRight, true, false); }
                else { g.BeginFigure(paper.TopLeft, false, false); g.LineTo(new Point(paper.X + pw / 2, paper.Y + ph * 0.35), true, false); g.LineTo(paper.TopRight, true, false); }
            }
            dc.DrawGeometry(null, flapPen, tri);
        }

        // Az oldal jelölése
        var side = T(f.PrintSideUp ? "nyomtatandó oldal FELÜL" : "nyomtatandó oldal ALUL (ön a hátoldalt látja)", 11,
            f.PrintSideUp ? new SolidColorBrush(Color.FromRgb(0x2E, 0x7D, 0x32)) : new SolidColorBrush(Color.FromRgb(0xC6, 0x28, 0x28)), true);
        dc.DrawText(side, new Point(paper.X + (pw - side.Width) / 2, paper.Y + ph / 2 + 6));

        // „A” betű: a dokumentum teteje
        var a = T("A", 22, Brushes.Black, true);
        var center = new Point(paper.X + pw / 2, paper.Y + ph / 2 - 16);
        dc.PushTransform(new RotateTransform(DocumentRotation, center.X, center.Y));
        dc.DrawText(a, new Point(center.X - a.Width / 2, center.Y - a.Height / 2));
        dc.Pop();

        // Bevezetési nyíl
        var arrowPen = new Pen(new SolidColorBrush(Color.FromRgb(0x15, 0x65, 0xC0)), 3);
        var ax = paper.X + pw / 2;
        dc.DrawLine(arrowPen, new Point(ax, paper.Y - 4), new Point(ax, printer.Bottom + 4));
        dc.DrawLine(arrowPen, new Point(ax, printer.Bottom + 4), new Point(ax - 7, printer.Bottom + 13));
        dc.DrawLine(arrowPen, new Point(ax, printer.Bottom + 4), new Point(ax + 7, printer.Bottom + 13));
        var le = T(f.LeadingEdge == FeedEdge.LongEdge ? "hosszú él előre" : "rövid él előre", 11);
        dc.DrawText(le, new Point(ax + 10, printer.Bottom + 6));
    }
}
