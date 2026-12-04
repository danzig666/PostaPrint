using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using PostaPrint.Rendering;

namespace PostaPrint.App.Controls;

/// <summary>Előnézet eszköztárral: nagyítás, igazítás, 1:1, vonalzó, rács, zónák, háttér, nyomtatási terület.</summary>
public partial class PreviewPane : UserControl
{
    private bool _fitMode = true;

    public PreviewPane()
    {
        InitializeComponent();
        var s = App.Services.Settings;
        RulersToggle.IsChecked = s.ShowRulers;
        GridToggle.IsChecked = s.ShowGrid;
        ZonesToggle.IsChecked = s.ShowGuides;
        BackgroundToggle.IsChecked = s.ShowBackground;
        View.ScreenScale = s.ScreenScale <= 0 ? 1 : s.ScreenScale;
        View.PointerMm += (_, p) => StatusText.Text = string.Format(CultureInfo.GetCultureInfo("hu-HU"), "{0}. oldal   X: {1:0.0} mm   Y: {2:0.0} mm{3}", p.Page + 1, p.X, p.Y, Extra);
        ApplyToggles();
        App.Services.SettingsChanged += (_, _) => View.ScreenScale = App.Services.Settings.ScreenScale <= 0 ? 1 : App.Services.Settings.ScreenScale;
    }

    public PageView PageView => View;

    /// <summary>Kiegészítő állapotszöveg (pl. figyelmeztetések száma).</summary>
    public string Extra { get; set; } = "";

    /// <summary>Nyomtatandó háttér (teljes nyomtatvány üres papírra) – a „Csak nyomtatandó” nézethez.</summary>
    public bool PrintBackground { get; set; }

    public double PrintableMarginMm { get; set; } = 4;

    public IReadOnlyList<RenderedPage>? Pages
    {
        get => View.Pages;
        set
        {
            View.Pages = value;
            if (_fitMode) Dispatcher.BeginInvoke(DoFit, System.Windows.Threading.DispatcherPriority.Loaded);
            StatusText.Text = value == null || value.Count == 0 ? "" : string.Join("   ", value.Select((p, i) =>
                string.Format(CultureInfo.GetCultureInfo("hu-HU"), "{0}: {1:0.##} × {2:0.##} mm", p.Name.Length > 0 ? p.Name : $"{i + 1}. oldal", p.Size.Width, p.Size.Height))) + Extra;
        }
    }

    public bool EditMode { get => View.EditMode; set => View.EditMode = value; }

    private void ApplyToggles()
    {
        View.ShowRulers = RulersToggle.IsChecked == true;
        View.ShowGrid = GridToggle.IsChecked == true;
        View.PrintableMarginMm = MarginToggle.IsChecked == true ? PrintableMarginMm : 0;
        RenderLayers layers;
        if (PrintableOnlyToggle.IsChecked == true)
            layers = PrintBackground ? RenderLayers.PrintWithBackground : RenderLayers.Print;
        else
        {
            layers = RenderLayers.Content | RenderLayers.NonPrintable;
            if (ZonesToggle.IsChecked == true) layers |= RenderLayers.Guides;
            if (BackgroundToggle.IsChecked == true) layers |= RenderLayers.Background;
        }
        View.Layers = layers;
    }

    public void Refresh() => ApplyToggles();

    private void Toggle_Click(object sender, RoutedEventArgs e)
    {
        ApplyToggles();
        var s = App.Services.Settings;
        s.ShowRulers = RulersToggle.IsChecked == true;
        s.ShowGrid = GridToggle.IsChecked == true;
        s.ShowGuides = ZonesToggle.IsChecked == true;
        s.ShowBackground = BackgroundToggle.IsChecked == true;
        App.Services.SaveSettings();
        if (_fitMode) DoFit();
    }

    private void SetZoom(double z)
    {
        View.Zoom = Math.Clamp(z, 0.1, 8);
        ZoomText.Text = $"{View.Zoom * 100:0}%";
    }

    private void ZoomIn_Click(object sender, RoutedEventArgs e) { _fitMode = false; SetZoom(View.Zoom * 1.25); }
    private void ZoomOut_Click(object sender, RoutedEventArgs e) { _fitMode = false; SetZoom(View.Zoom / 1.25); }
    private void Fit_Click(object sender, RoutedEventArgs e) { _fitMode = true; DoFit(); }
    private void Actual_Click(object sender, RoutedEventArgs e) { _fitMode = false; SetZoom(1); }

    private void DoFit() => SetZoom(View.FitZoom(new Size(Scroller.ViewportWidth > 0 ? Scroller.ViewportWidth : Scroller.ActualWidth, Scroller.ViewportHeight > 0 ? Scroller.ViewportHeight : Scroller.ActualHeight)));

    private void Scroller_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (_fitMode) DoFit();
    }

    protected override void OnPreviewMouseWheel(System.Windows.Input.MouseWheelEventArgs e)
    {
        base.OnPreviewMouseWheel(e);
        if (System.Windows.Input.Keyboard.Modifiers.HasFlag(System.Windows.Input.ModifierKeys.Control))
        {
            _fitMode = false;
            SetZoom(View.Zoom * (e.Delta > 0 ? 1.15 : 1 / 1.15));
            e.Handled = true;
        }
    }
}
