using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using PostaPrint.App.Services;
using PostaPrint.Core.Model;
using PostaPrint.Rendering;
using PostaPrint.Templates;

namespace PostaPrint.App.Views;

/// <summary>Címzett-etikettek A4 ívre: sor/oszlop, méretek, közök, margók, kezdőpozíció; előnézet, PDF, nyomtatás.</summary>
public partial class LabelSheetWindow : Window
{
    private static readonly CultureInfo Hu = CultureInfo.GetCultureInfo("hu-HU");
    private readonly IReadOnlyList<Shipment> _shipments;
    private bool _loading;
    private List<RenderedPage> _pages = new();

    public LabelSheetWindow(IReadOnlyList<Shipment> shipments)
    {
        InitializeComponent();
        _shipments = shipments;
        var presets = LabelSheetSpec.Presets.Select(p => p.Clone()).ToList();
        presets.AddRange(App.Services.LabelSheets.All().Select(x => x.Value));
        var current = App.Services.Settings.LabelSheet;
        if (!presets.Any(p => p.Name == current.Name)) presets.Insert(0, current.Clone());
        PresetBox.ItemsSource = presets;
        var templates = App.Services.Templates.All.Where(t => t.Kind == DocumentKind.Label).ToList();
        TemplateBox.ItemsSource = templates;
        TemplateBox.SelectedItem = templates.FirstOrDefault(t => t.Id == App.Services.Settings.LabelTemplateId) ?? templates.FirstOrDefault();
        PresetBox.SelectedItem = presets.First(p => p.Name == current.Name);
        Title = $"Etikettív – {shipments.Count} címzett";
    }

    private void PresetBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (PresetBox.SelectedItem is not LabelSheetSpec s) return;
        _loading = true;
        Cols.Text = s.Columns.ToString(); Rows.Text = s.Rows.ToString();
        LW.Text = s.LabelWidth.ToString("0.##", Hu); LH.Text = s.LabelHeight.ToString("0.##", Hu);
        ML.Text = s.MarginLeft.ToString("0.##", Hu); MT.Text = s.MarginTop.ToString("0.##", Hu);
        GX.Text = s.GapX.ToString("0.##", Hu); GY.Text = s.GapY.ToString("0.##", Hu);
        // A sablon méretéhez illő etikett-sablon előválasztása.
        var match = (TemplateBox.ItemsSource as IEnumerable<DocumentTemplate>)?.FirstOrDefault(t => Math.Abs(t.Size.Width - s.LabelWidth) < 1 && Math.Abs(t.Size.Height - s.LabelHeight) < 1);
        if (match != null) TemplateBox.SelectedItem = match;
        _loading = false;
        Rebuild();
    }

    private void Changed(object sender, RoutedEventArgs e)
    {
        if (!_loading && IsLoaded) Rebuild();
    }

    private static double D(TextBox t) => double.TryParse(t.Text.Replace('.', ','), NumberStyles.Float, Hu, out var v) ? v : 0;
    private static int I(TextBox t) => int.TryParse(t.Text, out var v) ? v : 0;

    private LabelSheetSpec ReadSpec() => new()
    {
        Name = (PresetBox.SelectedItem as LabelSheetSpec)?.Name ?? "Egyedi",
        Columns = I(Cols), Rows = I(Rows), LabelWidth = D(LW), LabelHeight = D(LH),
        MarginLeft = D(ML), MarginTop = D(MT), GapX = D(GX), GapY = D(GY),
    };

    private void Rebuild()
    {
        if (TemplateBox.SelectedItem is not DocumentTemplate t) return;
        var spec = ReadSpec();
        var issues = spec.Validate().ToList();
        if (Math.Abs(t.Size.Width - spec.LabelWidth) > 0.5 || Math.Abs(t.Size.Height - spec.LabelHeight) > 0.5)
            issues.Add(new ValidationIssue(Severity.Warning, $"A sablon mérete ({t.Size.Width:0.#} × {t.Size.Height:0.#} mm) eltér az etikett méretétől."));
        Issues.Text = string.Join("\n", issues.Select(i => i.ToString()));
        if (issues.Any(i => i.Severity == Severity.Error)) { Preview.Pages = null; _pages.Clear(); return; }
        var labels = _shipments.Select(s => App.Services.Documents.PrepareTemplate(t, App.Services.Documents.DataFor(s), RenderLayers.Print).Rendered.Pages[0]).ToList();
        var start = Math.Clamp(I(Start), 0, Math.Max(0, spec.PerSheet - 1));
        _pages = LabelSheetComposer.Compose(spec, labels, start, drawOutlines: true);
        Preview.Refresh();
        Preview.Pages = Outlines.IsChecked == true ? _pages : LabelSheetComposer.Compose(spec, labels, start, drawOutlines: false);
    }

    private PreparedDocument SheetDocument()
    {
        var spec = ReadSpec();
        var t = new DocumentTemplate { Id = "label-sheet", Name = "Etikettív", Kind = DocumentKind.Label, WidthMm = spec.SheetWidth, HeightMm = spec.SheetHeight };
        var doc = new RenderedDocument { Template = t };
        doc.Pages.AddRange(_pages);
        return new PreparedDocument(DocumentKind.Label, t, doc);
    }

    private void Print_Click(object sender, RoutedEventArgs e)
    {
        if (_pages.Count == 0) return;
        var step = new PrintStep { Title = $"Etikettív – {_pages.Count} lap", Document = SheetDocument(), Profile = App.Services.Documents.ProfileFor(DocumentKind.Label) };
        new PrintAllWindow(new[] { step }) { Owner = this, Title = "Etikettív nyomtatása" }.ShowDialog();
    }

    private void Pdf_Click(object sender, RoutedEventArgs e)
    {
        if (_pages.Count == 0) return;
        var dlg = new SaveFileDialog { Filter = "PDF (*.pdf)|*.pdf", FileName = $"{DateTime.Today:yyyy-MM-dd}_etikettek_{_shipments.Count}db.pdf" };
        if (dlg.ShowDialog(this) != true) return;
        App.Services.Documents.SavePdf(new[] { (SheetDocument(), RenderLayers.Print) }, dlg.FileName, "Etikettek");
        ShipmentPage.OpenFile(dlg.FileName);
    }

    private void SaveSpec_Click(object sender, RoutedEventArgs e)
    {
        var spec = ReadSpec();
        var name = InputBox.Ask(this, "Az ív-beállítás neve:", "Etikettív", spec.Name);
        if (string.IsNullOrWhiteSpace(name)) return;
        spec.Name = name.Trim();
        App.Services.LabelSheets.Save(spec.Name, spec);
        var s = App.Services.Settings;
        s.LabelSheet = spec;
        if (TemplateBox.SelectedItem is DocumentTemplate t) s.LabelTemplateId = t.Id;
        App.Services.SaveSettings(s);
    }
}
