using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Win32;
using PostaPrint.App.Services;
using PostaPrint.Core.Model;
using PostaPrint.Core.Text;

namespace PostaPrint.App.Views;

public sealed class KindChoice(DocumentKind kind, string text, bool selected) : ObservableObject
{
    public DocumentKind Kind { get; } = kind;
    public string Text { get; } = text;
    private bool _selected = selected;
    public bool Selected { get => _selected; set => SetProperty(ref _selected, value); }
}

/// <summary>PDF-export egy küldeményhez: dokumentumok és mód kiválasztása, fájlnév a sablon szerint.</summary>
public partial class PdfExportWindow : Window
{
    private readonly Shipment _s;
    private readonly List<KindChoice> _kinds;

    public string SavedPath { get; private set; } = "";

    public PdfExportWindow(Shipment s, IEnumerable<DocumentKind>? only = null)
    {
        InitializeComponent();
        _s = s;
        var docs = App.Services.Documents;
        var kinds = (only ?? docs.RequiredKinds(s)).ToList();
        if (s.EnvelopeOptions.Window && !kinds.Contains(DocumentKind.Envelope)) kinds.Insert(0, DocumentKind.Envelope);
        _kinds = kinds.Select(k => new KindChoice(k, DocumentNames.Display(k, App.Services.Templates.For(k, s)), true)).ToList();
        if (only == null) _kinds.Add(new KindChoice(DocumentKind.Label, "Címzett-etikett", false));
        KindsList.ItemsSource = _kinds;
        var dir = docs.DefaultPdfDirectory(s);
        var single = kinds.Count == 1 ? kinds[0] : DocumentKind.Custom;
        var name = docs.SuggestFileName(s, single == DocumentKind.Custom ? DocumentKind.Envelope : single);
        if (single == DocumentKind.Custom) name = name.Replace("_Boritek", "_Kuldemeny");
        PathBox.Text = Path.Combine(dir, name);
        OpenAfter.IsChecked = App.Services.Settings.OpenPdfAfterExport;
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog
        {
            Filter = "PDF-fájl (*.pdf)|*.pdf",
            FileName = Path.GetFileName(PathBox.Text),
            InitialDirectory = Directory.Exists(Path.GetDirectoryName(PathBox.Text)) ? Path.GetDirectoryName(PathBox.Text) : App.Services.Paths.DocumentsDirectoryDefault,
        };
        if (dlg.ShowDialog(this) == true) PathBox.Text = dlg.FileName;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var kinds = _kinds.Where(k => k.Selected).Select(k => k.Kind).ToList();
        if (kinds.Count == 0) { MessageBox.Show(this, "Válasszon legalább egy dokumentumot."); return; }
        var mode = ModeFull.IsChecked == true ? PdfExportMode.Full : PdfExportMode.DataOnly;
        var path = PathBox.Text.Trim();
        if (!path.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) path += ".pdf";
        try
        {
            var docs = App.Services.Documents;
            var dir = Path.GetDirectoryName(Path.GetFullPath(path))!;
            Directory.CreateDirectory(dir);
            var written = new List<string>();
            if (SeparateFiles.IsChecked == true)
            {
                foreach (var k in kinds)
                {
                    var file = FileNameTemplate.MakeUnique(dir, docs.SuggestFileName(_s, k, App.Services.Templates.For(k, _s)));
                    written.Add(docs.ExportShipmentPdf(_s, new[] { k }, mode, file));
                }
            }
            else
            {
                if (File.Exists(path) && MessageBox.Show(this, $"A fájl már létezik:\n{path}\n\nFelülírja?", Title, MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                written.Add(docs.ExportShipmentPdf(_s, kinds, mode, path));
            }
            var settings = App.Services.Settings;
            settings.LastPdfDirectory = Directory.GetParent(dir)?.FullName is { } parent && App.Services.Settings.SubfolderByDate ? parent : dir;
            settings.OpenPdfAfterExport = OpenAfter.IsChecked == true;
            App.Services.SaveSettings(settings);
            foreach (var w in written)
                _s.Documents.Add(new ShipmentDocumentRef { Kind = kinds.Count == 1 ? kinds[0] : DocumentKind.Custom, FilePath = w });
            SavedPath = string.Join(", ", written);
            if (OpenAfter.IsChecked == true) ShipmentPage.OpenFile(written[0]);
            DialogResult = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            MessageBox.Show(this, $"A PDF nem menthető:\n{ex.Message}", Title, MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
