using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;
using PostaPrint.App.Services;
using PostaPrint.Integrations;
using PostaPrint.Rendering;
using PostaPrint.Templates;

namespace PostaPrint.App.Views;

public sealed class FormRow(OfficialForm form, string status, bool ok)
{
    public OfficialForm Form { get; } = form;
    public string StatusText { get; } = status;
    public Brush StatusBrush { get; } = (Brush)Application.Current.Resources[ok ? "OkBrush" : "WarningBrush"];
}

/// <summary>Hivatalos nyomtatványok: állapot, letöltés a dokumentált URL-ről, importálás, ellenőrzés, előnézet.</summary>
public partial class FormsPage : UserControl, IPage
{
    public FormsPage() => InitializeComponent();

    void IPage.OnShown() => Reload();

    private string Dir => App.Services.Paths.OfficialFormsDirectory;

    private void Reload()
    {
        FormsList.ItemsSource = OfficialForm.All.Select(f =>
        {
            var path = f.ResolvePath(Dir);
            if (path == null)
                return new FormRow(f, "Nem érhető el (a programba épített példány is hiányzik). Töltse le vagy importálja; nélküle csak az adatok nyomtathatók előnyomott nyomtatványra.", false);
            var problems = f.Verify(path);
            var which = path == f.BuiltInPath
                ? "Beépített példány (a programmal szállítva)"
                : "Saját letöltött/importált példány (elsőbbséget élvez a beépítettel szemben)";
            var info = $"{which}: {File.GetLastWriteTime(path):yyyy.MM.dd}, {new FileInfo(path).Length / 1024} kB.";
            return problems.Count == 0
                ? new FormRow(f, info + " A geometria megfelel a sablonnak.", true)
                : new FormRow(f, info + " Eltérés: " + string.Join(" ", problems) + " A sablon helyzetét ellenőrizni kell (Sablonszerkesztő).", false);
        }).ToList();
        if (Preview.Pages == null) ShowPreview(OfficialForm.All[0]);
    }

    private static OfficialForm FormOf(object sender) => ((FormRow)((FrameworkElement)sender).Tag).Form;

    private async void Download_Click(object sender, RoutedEventArgs e)
    {
        var f = FormOf(sender);
        if (MessageBox.Show(Window.GetWindow(this), $"Letölti a(z) {f.Number} nyomtatványt a Magyar Posta oldaláról?\n\n{f.Url}\n\nA program csak ezt az egy fájlt kéri le, más adatot nem küld.",
                "Letöltés", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        var btn = (Button)sender;
        btn.IsEnabled = false;
        try
        {
            var problems = await f.DownloadAsync(Dir);
            MessageBox.Show(Window.GetWindow(this), problems.Count == 0 ? "Letöltve és ellenőrizve." : "Letöltve, de eltérést találtam:\n\n" + string.Join("\n", problems), "Letöltés");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(Window.GetWindow(this), $"A letöltés nem sikerült:\n{ex.Message}\n\nA nyomtatványt böngészőben is letöltheti, majd az „Importálás fájlból” gombbal betöltheti.", "Letöltés", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally { btn.IsEnabled = true; }
        Reload();
        ShowPreview(f);
    }

    private void Import_Click(object sender, RoutedEventArgs e)
    {
        var f = FormOf(sender);
        var dlg = new OpenFileDialog { Filter = "PDF (*.pdf)|*.pdf" };
        if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
        var problems = f.Import(dlg.FileName, Dir);
        MessageBox.Show(Window.GetWindow(this), problems.Count == 0 ? "Importálva és ellenőrizve." : "Eredmény:\n\n" + string.Join("\n", problems), "Importálás");
        Reload();
        ShowPreview(f);
    }

    private void Preview_Click(object sender, RoutedEventArgs e) => ShowPreview(FormOf(sender));

    private void ShowPreview(OfficialForm f)
    {
        var t = App.Services.Templates.Resolve(f.TemplateId);
        var doc = App.Services.Documents.PrepareTemplate(t, new DocumentData(), RenderLayers.Preview | RenderLayers.NonPrintable, backSides: true);
        PreviewTitle.Text = $"{f.Number} – {t.Name} (sablon {t.Version}, ellenőrizve: {t.Metadata.LastVerified:yyyy.MM.dd})";
        Preview.PrintBackground = true;
        Preview.Refresh();
        Preview.Pages = doc.Rendered.Pages;
    }

    private void BlankPdf_Click(object sender, RoutedEventArgs e)
    {
        var f = FormOf(sender);
        if (f.ResolvePath(Dir) == null) { MessageBox.Show(Window.GetWindow(this), "Előbb töltse le vagy importálja a nyomtatványt."); return; }
        var dlg = new SaveFileDialog { Filter = "PDF (*.pdf)|*.pdf", FileName = $"{f.Number}_ures_{f.ExpectedTrim?.Width ?? 165:0}mm.pdf" };
        if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
        var t = App.Services.Templates.Resolve(f.TemplateId);
        var doc = App.Services.Documents.PrepareTemplate(t, new DocumentData(), RenderLayers.PrintWithBackground, backSides: true);
        App.Services.Documents.SavePdf(new[] { (doc, RenderLayers.Background) }, dlg.FileName, $"{f.Number} üres");
        ShipmentPage.OpenFile(dlg.FileName);
    }

    private void ReturnReceiptInfo_Click(object sender, RoutedEventArgs e) => ShipmentPage.OpenUrl(PostaLinks.ReturnReceipt);
    private void Addressing_Click(object sender, RoutedEventArgs e) => ShipmentPage.OpenUrl(PostaLinks.Addressing);
    private void FormsWeb_Click(object sender, RoutedEventArgs e) => ShipmentPage.OpenUrl(PostaLinks.Forms);
}
