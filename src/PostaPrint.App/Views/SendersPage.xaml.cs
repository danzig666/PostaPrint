using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using PostaPrint.App.ViewModels;
using PostaPrint.Core.Model;

namespace PostaPrint.App.Views;

public sealed class OverrideRow
{
    public required string BuiltInId { get; init; }
    public required string BuiltInName { get; init; }
    public required List<Choice<string>> Options { get; init; }
    public string Selected { get; set; } = "";
}

/// <summary>Feladói profilok (korlátlan számú). Szerkesztés másolaton, mentéskor íródik az adatbázisba.</summary>
public partial class SendersPage : UserControl, IPage
{
    private SenderProfile? _editing;
    private List<OverrideRow> _overrides = new();

    public SendersPage()
    {
        InitializeComponent();
        EnvelopeBox.ItemsSource = ShipmentViewModel.Envelopes.Where(e => e.Value != "EGYEDI").ToList();
        KindBox.ItemsSource = ShipmentViewModel.Kinds;
        Reload();
    }

    void IPage.OnShown() { }

    private void Reload(long? select = null)
    {
        var all = App.Services.Senders.GetAll();
        List.ItemsSource = all;
        List.SelectedItem = all.FirstOrDefault(s => s.Id == select) ?? all.FirstOrDefault();
        if (all.Count == 0) Edit(null);
    }

    private void List_SelectionChanged(object sender, SelectionChangedEventArgs e) => Edit(List.SelectedItem as SenderProfile);

    private void Edit(SenderProfile? s)
    {
        _editing = s?.Clone();
        Editor.DataContext = _editing;
        Editor.IsEnabled = _editing != null;
        if (_editing == null) return;
        DefPriority.IsChecked = _editing.DefaultServices.HasFlag(PostalServices.Priority);
        DefPersonal.IsChecked = _editing.DefaultServices.HasFlag(PostalServices.PersonalDelivery);
        DefEproof.IsChecked = _editing.DefaultServices.HasFlag(PostalServices.ElectronicProof);
        ShowLogo();
        var templates = App.Services.Templates;
        _overrides = templates.BuiltIn.Where(t => !t.Metadata.Historical).OrderBy(t => t.Kind).ThenBy(t => t.Name).Select(b =>
        {
            var opts = new List<Choice<string>> { new("", "(globális beállítás)") };
            opts.AddRange(templates.User.Where(u => u.BasedOn == b.Id || u.Kind == b.Kind && u.Size.MatchesIgnoringOrientation(b.Size))
                .Select(u => new Choice<string>(u.Id, u.Name)));
            return new OverrideRow { BuiltInId = b.Id, BuiltInName = b.Name, Options = opts, Selected = _editing.TemplateOverrides.GetValueOrDefault(b.Id, "") };
        }).Where(r => r.Options.Count > 1 || r.Selected.Length > 0).ToList();
        OverridesList.ItemsSource = _overrides;
        StatusText.Text = _overrides.Count == 0 ? "" : "";
    }

    private void ShowLogo()
    {
        LogoPreview.Source = null;
        if (_editing == null || string.IsNullOrWhiteSpace(_editing.LogoPath) || !File.Exists(_editing.LogoPath)) return;
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.UriSource = new Uri(_editing.LogoPath);
            bmp.EndInit();
            LogoPreview.Source = bmp;
        }
        catch (Exception ex) when (ex is NotSupportedException or IOException or UriFormatException) { StatusText.Text = "A logó nem olvasható: " + ex.Message; }
    }

    private void Save_Click(object sender, RoutedEventArgs e) => DoSave();

    bool IPage.Save() { DoSave(); return true; }
    bool IPage.New() { New_Click(this, new RoutedEventArgs()); return true; }

    private void DoSave()
    {
        if (_editing == null) return;
        // A kötés a fókusz elvesztésekor frissül: az aktív mezőt is átvesszük.
        if (Keyboard.FocusedElement is TextBox tb) tb.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        if (string.IsNullOrWhiteSpace(_editing.Name)) { StatusText.Text = "A név nem lehet üres."; return; }
        var extras = PostalServices.None;
        if (DefPriority.IsChecked == true) extras |= PostalServices.Priority;
        if (DefPersonal.IsChecked == true) extras |= PostalServices.PersonalDelivery;
        if (DefEproof.IsChecked == true) extras |= PostalServices.ElectronicProof;
        _editing.DefaultServices = ServiceRules.ServicesFor(_editing.DefaultShipmentKind, extras);
        _editing.TemplateOverrides = _overrides.Where(o => o.Selected.Length > 0).ToDictionary(o => o.BuiltInId, o => o.Selected);
        _editing.UpdatedAt = DateTime.Now;
        var issues = AddressValidator.Validate(_editing.MailingAddress);
        var id = App.Services.Senders.Save(_editing);
        App.Services.NotifyDataChanged("senders");
        Reload(id);
        StatusText.Text = _editing.MailingAddress.IsEmpty
            ? "Mentve. A levelezési cím üres – a borítékon csak a név jelenik meg."
            : issues.Any(i => i.Severity == Severity.Error) ? "Mentve, de a címben hiba van: " + string.Join("; ", issues.Where(i => i.Severity == Severity.Error).Select(i => i.Message)) : "Mentve.";
    }

    private void Revert_Click(object sender, RoutedEventArgs e) => Edit(List.SelectedItem as SenderProfile);

    private void New_Click(object sender, RoutedEventArgs e)
    {
        var id = App.Services.Senders.Save(new SenderProfile { Name = "Új feladó" });
        App.Services.NotifyDataChanged("senders");
        Reload(id);
    }

    private void Duplicate_Click(object sender, RoutedEventArgs e)
    {
        if (List.SelectedItem is not SenderProfile s) return;
        var c = s.Clone();
        c.Id = 0;
        c.Name += " (másolat)";
        var id = App.Services.Senders.Save(c);
        App.Services.NotifyDataChanged("senders");
        Reload(id);
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (List.SelectedItem is not SenderProfile s) return;
        if (MessageBox.Show(Window.GetWindow(this), $"Törli a(z) „{s.Name}” feladót? A korábbi küldemények megőrzik a feladó adatait (pillanatkép).", "Feladó törlése",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        App.Services.Senders.Delete(s.Id);
        App.Services.NotifyDataChanged("senders");
        Reload();
    }

    private void Logo_Click(object sender, RoutedEventArgs e)
    {
        if (_editing == null) return;
        var dlg = new OpenFileDialog { Filter = "Képek (*.png;*.jpg;*.jpeg;*.tif;*.tiff;*.bmp)|*.png;*.jpg;*.jpeg;*.tif;*.tiff;*.bmp" };
        if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
        // A logó az adatkönyvtárba másolódik, így a mentés és a hordozható mód is tartalmazza.
        var dir = App.Services.Paths.AssetsDirectory;
        Directory.CreateDirectory(dir);
        var target = PostaPrint.Core.Text.FileNameTemplate.MakeUnique(dir, "logo_" + PostaPrint.Core.Text.TextNormalizer.FileSafe(_editing.Name, 30) + Path.GetExtension(dlg.FileName));
        File.Copy(dlg.FileName, target);
        _editing.LogoPath = target;
        Editor.DataContext = null;
        Editor.DataContext = _editing;
        ShowLogo();
    }

    private void RemoveLogo_Click(object sender, RoutedEventArgs e)
    {
        if (_editing == null) return;
        _editing.LogoPath = "";
        Editor.DataContext = null;
        Editor.DataContext = _editing;
        ShowLogo();
    }
}
