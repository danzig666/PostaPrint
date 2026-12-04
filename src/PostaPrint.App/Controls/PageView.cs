using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using PostaPrint.Core.Geometry;
using PostaPrint.Rendering;

namespace PostaPrint.App.Controls;

public sealed class ElementsMovedEventArgs(int pageIndex, IReadOnlyList<string> ids, double dxMm, double dyMm) : EventArgs
{
    public int PageIndex { get; } = pageIndex;
    public IReadOnlyList<string> Ids { get; } = ids;
    public double DxMm { get; } = dxMm;
    public double DyMm { get; } = dyMm;
}

public sealed class SelectionChangedMmEventArgs(int pageIndex, IReadOnlyList<string> ids) : EventArgs
{
    public int PageIndex { get; } = pageIndex;
    public IReadOnlyList<string> Ids { get; } = ids;
}

/// <summary>
/// Oldal(ak) megjelenítése mm-pontosan, ugyanazzal a rajzolóval, mint a nyomtatás. A nagyítás 1,0 értéke
/// a fizikai 1:1 méret (96 DIP/hüvelyk, a képernyő-kalibrációs szorzóval korrigálva).
/// Szerkesztő módban az elemek kijelölhetők és egérrel mozgathatók.
/// </summary>
public sealed class PageView : FrameworkElement
{
    private const double Gap = 12; // DIP az oldalak között
    private const double RulerSize = 18; // DIP

    public static readonly DependencyProperty PagesProperty = Reg(nameof(Pages), typeof(IReadOnlyList<RenderedPage>), null, true);
    public static readonly DependencyProperty LayersProperty = Reg(nameof(Layers), typeof(RenderLayers), RenderLayers.Preview);
    public static readonly DependencyProperty ZoomProperty = Reg(nameof(Zoom), typeof(double), 1.0, true);
    public static readonly DependencyProperty ScreenScaleProperty = Reg(nameof(ScreenScale), typeof(double), 1.0, true);
    public static readonly DependencyProperty ShowRulersProperty = Reg(nameof(ShowRulers), typeof(bool), true, true);
    public static readonly DependencyProperty ShowGridProperty = Reg(nameof(ShowGrid), typeof(bool), false);
    public static readonly DependencyProperty GridStepMmProperty = Reg(nameof(GridStepMm), typeof(double), 5.0);
    public static readonly DependencyProperty PrintableMarginMmProperty = Reg(nameof(PrintableMarginMm), typeof(double), 0.0);
    public static readonly DependencyProperty EditModeProperty = Reg(nameof(EditMode), typeof(bool), false);
    public static readonly DependencyProperty SnapMmProperty = Reg(nameof(SnapMm), typeof(double), 0.5);

    private static DependencyProperty Reg(string name, Type t, object? def, bool measure = false) =>
        DependencyProperty.Register(name, t, typeof(PageView), new FrameworkPropertyMetadata(def,
            measure ? FrameworkPropertyMetadataOptions.AffectsMeasure | FrameworkPropertyMetadataOptions.AffectsRender : FrameworkPropertyMetadataOptions.AffectsRender));

    public IReadOnlyList<RenderedPage>? Pages { get => (IReadOnlyList<RenderedPage>?)GetValue(PagesProperty); set => SetValue(PagesProperty, value); }
    public RenderLayers Layers { get => (RenderLayers)GetValue(LayersProperty); set => SetValue(LayersProperty, value); }
    public double Zoom { get => (double)GetValue(ZoomProperty); set => SetValue(ZoomProperty, value); }
    public double ScreenScale { get => (double)GetValue(ScreenScaleProperty); set => SetValue(ScreenScaleProperty, value); }
    public bool ShowRulers { get => (bool)GetValue(ShowRulersProperty); set => SetValue(ShowRulersProperty, value); }
    public bool ShowGrid { get => (bool)GetValue(ShowGridProperty); set => SetValue(ShowGridProperty, value); }
    public double GridStepMm { get => (double)GetValue(GridStepMmProperty); set => SetValue(GridStepMmProperty, value); }
    /// <summary>Nem nyomtatható szegély (mm) szemléltetése; 0 = nincs.</summary>
    public double PrintableMarginMm { get => (double)GetValue(PrintableMarginMmProperty); set => SetValue(PrintableMarginMmProperty, value); }
    public bool EditMode { get => (bool)GetValue(EditModeProperty); set => SetValue(EditModeProperty, value); }
    public double SnapMm { get => (double)GetValue(SnapMmProperty); set => SetValue(SnapMmProperty, value); }

    public List<string> SelectedIds { get; } = new();
    public int SelectedPage { get; private set; }

    public event EventHandler<ElementsMovedEventArgs>? ElementsMoved;
    public event EventHandler<SelectionChangedMmEventArgs>? SelectionChanged;
    /// <summary>Kurzor helye mm-ben (oldal, X, Y) – állapotsorhoz.</summary>
    public event EventHandler<(int Page, double X, double Y)>? PointerMm;

    private Point? _dragStart;
    private Vector _dragDelta;
    private int _dragPage;

    public PageView()
    {
        Focusable = true;
        ClipToBounds = true;
        WeakEventHandler();
    }

    private void WeakEventHandler()
    {
        EventHandler h = (_, _) => Dispatcher.BeginInvoke(InvalidateVisual);
        BackgroundRasterCache.Shared.ImageReady += h;
        Unloaded += (_, _) => BackgroundRasterCache.Shared.ImageReady -= h;
        Loaded += (_, _) => { BackgroundRasterCache.Shared.ImageReady -= h; BackgroundRasterCache.Shared.ImageReady += h; };
    }

    public double DipPerMm => 96.0 / 25.4 * Zoom * ScreenScale;
    private double Offset => ShowRulers ? RulerSize + 4 : 6;

    /// <summary>Oldalak bal felső sarka DIP-ben.</summary>
    private List<(RenderedPage Page, Point Origin)> PageOrigins()
    {
        var list = new List<(RenderedPage, Point)>();
        if (Pages == null) return list;
        var y = Offset;
        foreach (var p in Pages)
        {
            list.Add((p, new Point(Offset, y)));
            y += p.Size.Height * DipPerMm + Gap + (ShowRulers ? RulerSize : 0);
        }
        return list;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (Pages == null || Pages.Count == 0) return new Size(0, 0);
        var w = Pages.Max(p => p.Size.Width) * DipPerMm + Offset + 8;
        var h = Pages.Sum(p => p.Size.Height * DipPerMm + Gap + (ShowRulers ? RulerSize : 0)) + Offset;
        return new Size(w, h);
    }

    /// <summary>Az a nagyítás, amelynél minden oldal szélessége és az első oldal magassága elfér.</summary>
    public double FitZoom(Size viewport)
    {
        if (Pages == null || Pages.Count == 0 || viewport.Width <= 0 || viewport.Height <= 0) return 1;
        var baseDip = 96.0 / 25.4 * ScreenScale;
        var wMm = Pages.Max(p => p.Size.Width);
        var hMm = Pages[0].Size.Height;
        var avail = new Size(viewport.Width - (ShowRulers ? RulerSize + 24 : 24), viewport.Height - (ShowRulers ? RulerSize + 24 : 24));
        return Math.Clamp(Math.Min(avail.Width / (wMm * baseDip), avail.Height / (hMm * baseDip)), 0.1, 8);
    }

    private static readonly Brush PaperBrush = Freeze(new SolidColorBrush(Colors.White));
    private static readonly Pen PaperPen = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(0x9E, 0x9E, 0x9E)), 1));
    private static readonly Brush ShadowBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x30, 0, 0, 0)));
    private static readonly Pen GridPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0x40, 0x42, 0x85, 0xF4)), 0.6));
    private static readonly Pen MarginPen = Freeze(new Pen(new SolidColorBrush(Color.FromArgb(0xC0, 0xE5, 0x39, 0x35)), 1) { DashStyle = DashStyles.Dash });
    private static readonly Brush RulerBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xF5, 0xF5, 0xF5)));
    private static readonly Pen RulerPen = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(0x61, 0x61, 0x61)), 0.8));
    private static readonly Brush RulerText = Freeze(new SolidColorBrush(Color.FromRgb(0x42, 0x42, 0x42)));
    private static readonly Pen DragPen = Freeze(new Pen(new SolidColorBrush(Color.FromRgb(0x15, 0x65, 0xC0)), 1) { DashStyle = DashStyles.Dot });

    private static T Freeze<T>(T f) where T : Freezable { f.Freeze(); return f; }

    protected override void OnRender(DrawingContext dc)
    {
        // Háttér a kattintásokhoz (átlátszó).
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        var k = DipPerMm;
        var index = 0;
        foreach (var (page, origin) in PageOrigins())
        {
            var w = page.Size.Width * k;
            var h = page.Size.Height * k;
            var rect = new Rect(origin, new Size(w, h));
            dc.DrawRectangle(ShadowBrush, null, new Rect(rect.X + 3, rect.Y + 3, w, h));
            // A papír a sötét témában is fehér marad.
            dc.DrawRectangle(PaperBrush, PaperPen, rect);

            dc.PushClip(new RectangleGeometry(rect));
            var toDevice = Affine.Scaling(k, k).Then(Affine.Translation(origin.X, origin.Y));
            WpfRenderer.Render(dc, page, toDevice, new WpfRenderOptions
            {
                Layers = Layers,
                BackgroundDpi = Math.Clamp(96 * Zoom * ScreenScale * (VisualTreeHelper.GetDpi(this).DpiScaleX), 96, 300),
                HighlightElements = index == SelectedPage ? SelectedIds : null,
            });
            if (ShowGrid) DrawGrid(dc, rect, page.Size, k);
            if (PrintableMarginMm > 0)
            {
                var m = PrintableMarginMm * k;
                dc.DrawRectangle(null, MarginPen, new Rect(rect.X + m, rect.Y + m, Math.Max(0, w - 2 * m), Math.Max(0, h - 2 * m)));
            }
            if (_dragStart != null && index == _dragPage && SelectedIds.Count > 0)
            {
                foreach (var id in SelectedIds)
                {
                    if (!page.ElementBounds.TryGetValue(id, out var b)) continue;
                    dc.DrawRectangle(null, DragPen, new Rect(origin.X + b.X * k + _dragDelta.X, origin.Y + b.Y * k + _dragDelta.Y, b.Width * k, b.Height * k));
                }
            }
            dc.Pop();

            if (ShowRulers) DrawRulers(dc, rect, page.Size, k);
            index++;
        }
    }

    private void DrawGrid(DrawingContext dc, Rect rect, SizeMm size, double k)
    {
        var step = GridStepMm <= 0 ? 5 : GridStepMm;
        while (step * k < 6) step *= 2;
        for (var x = step; x < size.Width; x += step)
            dc.DrawLine(GridPen, new Point(rect.X + x * k, rect.Y), new Point(rect.X + x * k, rect.Bottom));
        for (var y = step; y < size.Height; y += step)
            dc.DrawLine(GridPen, new Point(rect.X, rect.Y + y * k), new Point(rect.Right, rect.Y + y * k));
    }

    private void DrawRulers(DrawingContext dc, Rect rect, SizeMm size, double k)
    {
        var top = new Rect(rect.X, rect.Y - RulerSize - 2, rect.Width, RulerSize);
        var left = new Rect(rect.X - RulerSize - 2, rect.Y, RulerSize, rect.Height);
        dc.DrawRectangle(RulerBrush, RulerPen, top);
        dc.DrawRectangle(RulerBrush, RulerPen, left);
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var labelEvery = k >= 4 ? 10 : k >= 2 ? 20 : 50;
        for (var mm = 0; mm <= (int)size.Width; mm++)
        {
            var len = mm % 10 == 0 ? 9 : mm % 5 == 0 ? 6 : 3;
            if (len == 3 && k < 2.5) continue;
            var x = rect.X + mm * k;
            dc.DrawLine(RulerPen, new Point(x, top.Bottom), new Point(x, top.Bottom - len));
            if (mm % labelEvery == 0 && mm > 0)
                dc.DrawText(Label(mm.ToString(CultureInfo.InvariantCulture), dpi), new Point(x + 1, top.Y));
        }
        for (var mm = 0; mm <= (int)size.Height; mm++)
        {
            var len = mm % 10 == 0 ? 9 : mm % 5 == 0 ? 6 : 3;
            if (len == 3 && k < 2.5) continue;
            var y = rect.Y + mm * k;
            dc.DrawLine(RulerPen, new Point(left.Right, y), new Point(left.Right - len, y));
            if (mm % labelEvery == 0 && mm > 0)
                dc.DrawText(Label(mm.ToString(CultureInfo.InvariantCulture), dpi), new Point(left.X + 1, y + 1));
        }
    }

    private FormattedText Label(string s, double pixelsPerDip) =>
        new(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 9, RulerText, pixelsPerDip);

    // ------------------------------------------------------------------ egér

    private (int Page, PointMm Mm)? HitPage(Point p)
    {
        var k = DipPerMm;
        var i = 0;
        foreach (var (page, origin) in PageOrigins())
        {
            var r = new Rect(origin, new Size(page.Size.Width * k, page.Size.Height * k));
            if (r.Contains(p)) return (i, new PointMm((p.X - origin.X) / k, (p.Y - origin.Y) / k));
            i++;
        }
        return null;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var p = e.GetPosition(this);
        if (HitPage(p) is { } hit) PointerMm?.Invoke(this, (hit.Page, hit.Mm.X, hit.Mm.Y));
        if (_dragStart is { } start && e.LeftButton == MouseButtonState.Pressed)
        {
            var d = p - start;
            if (SnapMm > 0 && !Keyboard.IsKeyDown(Key.LeftAlt))
            {
                var s = SnapMm * DipPerMm;
                d = new Vector(Math.Round(d.X / s) * s, Math.Round(d.Y / s) * s);
            }
            _dragDelta = d;
            InvalidateVisual();
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        Focus();
        if (!EditMode || Pages == null) return;
        var p = e.GetPosition(this);
        if (HitPage(p) is not { } hit) return;
        var page = Pages[hit.Page];
        // A legfelső (utoljára rajzolt) elem, amelyet a pont érint.
        var id = page.ElementBounds.Reverse().Where(kv => kv.Value.Inflate(0.8).Contains(hit.Mm)).Select(kv => kv.Key).FirstOrDefault();
        var ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control) || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
        if (hit.Page != SelectedPage) { SelectedIds.Clear(); SelectedPage = hit.Page; }
        if (id == null)
        {
            if (!ctrl) SelectedIds.Clear();
        }
        else if (ctrl)
        {
            if (!SelectedIds.Remove(id)) SelectedIds.Add(id);
        }
        else if (!SelectedIds.Contains(id))
        {
            SelectedIds.Clear();
            SelectedIds.Add(id);
        }
        SelectionChanged?.Invoke(this, new SelectionChangedMmEventArgs(SelectedPage, SelectedIds.ToList()));
        if (id != null && SelectedIds.Contains(id))
        {
            _dragStart = p;
            _dragDelta = default;
            _dragPage = hit.Page;
            CaptureMouse();
        }
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (_dragStart == null) return;
        ReleaseMouseCapture();
        var d = _dragDelta;
        _dragStart = null;
        _dragDelta = default;
        if (Math.Abs(d.X) > 0.5 || Math.Abs(d.Y) > 0.5)
            ElementsMoved?.Invoke(this, new ElementsMovedEventArgs(_dragPage, SelectedIds.ToList(), d.X / DipPerMm, d.Y / DipPerMm));
        InvalidateVisual();
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            Zoom = Math.Clamp(Zoom * (e.Delta > 0 ? 1.15 : 1 / 1.15), 0.1, 8);
            e.Handled = true;
            return;
        }
        base.OnMouseWheel(e);
    }

    public void SetSelection(int page, IEnumerable<string> ids)
    {
        SelectedPage = page;
        SelectedIds.Clear();
        SelectedIds.AddRange(ids);
        InvalidateVisual();
    }
}
