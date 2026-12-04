using System.Windows;
using System.Windows.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using PostaPrint.App.Services;
using PostaPrint.App.ViewModels;
using PostaPrint.Core.Calibration;
using PostaPrint.Core.Geometry;
using PostaPrint.Core.Model;
using PostaPrint.Printing;
using PostaPrint.Rendering;
using PostaPrint.Templates;

namespace PostaPrint.App.Views;

public sealed class AssignRow : ObservableObject
{
    public required DocumentKind Kind { get; init; }
    public required string Label { get; init; }
    public required List<string> Options { get; init; }
    private string _selected = "";
    public string Selected { get => _selected; set => SetProperty(ref _selected, value); }
}

/// <summary>Nyomtatók, képességek, nyomtatási profilok (Xerox-előbeállítással), adagolási útmutató, kalibráció.</summary>
public partial class PrintersPage : UserControl, IPage
{
    private const string Default = "(alapértelmezés: szimulált nyomtató)";
    private List<PrinterInfo> _printers = new();
    private PrintProfile? _profile;
    private PrinterCapabilitiesInfo? _caps;
    private bool _loading;

    public PrintersPage()
    {
        InitializeComponent();
        PRotation.ItemsSource = new[] { 0, 90, 180, 270 };
        PMedia.ItemsSource = new[] { "", "Plain", "Envelope", "Label", "Thick", "Cardstock" };
        PDoc.ItemsSource = new List<Choice<DocumentKind?>> { new(null, "Bármely dokumentum") }
            .Concat(new[] { DocumentKind.Envelope, DocumentKind.PostingReceipt, DocumentKind.InternationalReturnReceipt, DocumentKind.WindowInsert, DocumentKind.Label, DocumentKind.CalibrationPage }
                .Select(k => new Choice<DocumentKind?>(k, DocumentNames.Display(k)))).ToList();
        FEdge.ItemsSource = new[] { new Choice<FeedEdge>(FeedEdge.ShortEdge, "Rövid él előre"), new Choice<FeedEdge>(FeedEdge.LongEdge, "Hosszú él előre") };
    }

    void IPage.OnShown()
    {
        LoadPrintersAsync();
        LoadProfiles();
        LoadAssignments();
        LoadCalibrations();
    }

    private async void LoadPrintersAsync()
    {
        CapsText.Text = "Nyomtatók lekérdezése…";
        try
        {
            // A hálózati nyomtatók lekérdezése lassú lehet: háttérszálon.
            _printers = await Task.Run(() => App.Services.Printer.GetPrinters().ToList());
        }
        catch (Exception ex) when (ex is System.Printing.PrintSystemException or InvalidOperationException)
        {
            _printers = App.Services.SimulatedPrinter.GetPrinters().ToList();
            CapsText.Text = "A Windows nyomtatók nem kérdezhetők le: " + ex.Message;
        }
        PrinterList.ItemsSource = _printers;
        PPrinter.ItemsSource = _printers;
        if (_printers.Count > 0 && PrinterList.SelectedIndex < 0) PrinterList.SelectedIndex = 0;
        if (_profile != null) SelectPrinterInEditor(_profile.PrinterName);
    }

    private void Refresh_Click(object sender, RoutedEventArgs e) => LoadPrintersAsync();

    private async void PrinterList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (PrinterList.SelectedItem is not PrinterInfo p) return;
        CapsText.Text = "Képességek lekérdezése…";
        var caps = await Task.Run(() => App.Services.Printer.GetCapabilities(p.Name));
        if (!ReferenceEquals(PrinterList.SelectedItem, p)) return;
        CapsText.Text = DescribeCaps(p, caps);
    }

    private static string DescribeCaps(PrinterInfo p, PrinterCapabilitiesInfo c)
    {
        if (c.Error != null) return "Hiba: " + c.Error;
        return $"{(p.IsOffline ? "OFFLINE  " : "")}{(p.IsNetwork ? "Hálózati  " : "")}{(p.IsDefault ? "Alapértelmezett" : "")}\n" +
               $"Papírforrások: {string.Join(", ", c.InputBins.Select(b => b.DisplayName))}\n" +
               $"Papírméretek: {c.MediaSizes.Count} db{(c.SupportsCustomSize ? ", egyedi méret támogatott" : ", egyedi méret NEM támogatott")}\n" +
               $"Papírtípusok: {string.Join(", ", c.MediaTypes.Take(12))}\n" +
               $"Kétoldalas: {(c.SupportsDuplex ? "igen" : "nem")}, színes: {(c.SupportsColor ? "igen" : "nem")}" +
               (c.ImageableArea is { } a ? $"\nNyomtatható terület (alap papíron): {a.X:0.#}/{a.Y:0.#} mm-től {a.Width:0.#} × {a.Height:0.#} mm" : "");
    }

    private void Prefs_Click(object sender, RoutedEventArgs e)
    {
        if (PrinterList.SelectedItem is PrinterInfo p) App.Services.Printer.OpenPrinterPreferences(p.Name);
    }

    private void Queue_Click(object sender, RoutedEventArgs e)
    {
        if (PrinterList.SelectedItem is PrinterInfo p) App.Services.Printer.OpenQueueWindow(p.Name);
    }

    // ------------------------------------------------------------------ profilok

    private void LoadProfiles(string? select = null)
    {
        var all = App.Services.PrintProfiles.All().Select(x => x.Value).ToList();
        ProfileList.ItemsSource = all;
        ProfileList.SelectedItem = all.FirstOrDefault(p => p.Name == select) ?? (select == null ? null : all.FirstOrDefault());
    }

    private void ProfileList_SelectionChanged(object sender, SelectionChangedEventArgs e) => EditProfile((ProfileList.SelectedItem as PrintProfile)?.Clone());

    private void EditProfile(PrintProfile? p)
    {
        _profile = p;
        ProfileEditor.IsEnabled = p != null;
        if (p == null) return;
        _loading = true;
        PName.Text = p.Name;
        SelectPrinterInEditor(p.PrinterName);
        PTrayName.Text = p.TrayDisplayName;
        PMedia.Text = p.MediaType;
        PRotation.SelectedItem = p.RotationDeg;
        PCopies.Text = p.Copies.ToString();
        PPrePrinted.IsChecked = p.PrePrinted;
        PDuplex.IsChecked = p.Duplex;
        PColor.IsChecked = p.Color;
        PDoc.SelectedValue = p.ForDocument;
        var f = p.Feed;
        FTray.Text = f.Tray; FEdge.SelectedValue = f.LeadingEdge; FTop.Text = f.TopEdgeDirection; FFlap.Text = f.Flap;
        FOrient.Text = f.DriverOrientation; FUp.IsChecked = f.PrintSideUp; FEnvelope.IsChecked = f.IsEnvelope; FNote.Text = f.Note; FSource.Text = f.Source;
        PresetInfo.Text = p.HardwarePreset == XeroxVersaLinkC7125.PresetId
            ? $"{XeroxVersaLinkC7125.Preset.Name}: {XeroxVersaLinkC7125.Preset.Notes}\nKézikönyv: {XeroxVersaLinkC7125.ManualUrl}"
            : "";
        _loading = false;
        UpdateGuide();
        ProfileStatus.Text = "";
    }

    private async void SelectPrinterInEditor(string name)
    {
        var printer = _printers.FirstOrDefault(x => x.Name == name);
        PPrinter.SelectedItem = printer;
        if (printer == null) { PBin.ItemsSource = null; return; }
        _caps = await Task.Run(() => App.Services.Printer.GetCapabilities(printer.Name));
        var bins = new List<InputBinOption> { new("", "Automatikus / illesztő szerint") };
        bins.AddRange(_caps.InputBins.Where(b => b.Key.Length > 0));
        PBin.ItemsSource = bins;
        PBin.SelectedItem = bins.FirstOrDefault(b => b.Key == _profile?.InputBin) ?? bins[0];
        PMedia.ItemsSource = new[] { "" }.Concat(_caps.MediaTypes).Distinct().ToList();
        if (_profile != null) PMedia.Text = _profile.MediaType;
    }

    private void PPrinter_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || _profile == null || PPrinter.SelectedItem is not PrinterInfo p) return;
        _profile.PrinterName = p.Name;
        SelectPrinterInEditor(p.Name);
    }

    private FeedInstruction ReadFeed() => new()
    {
        Tray = FTray.Text.Trim(),
        LeadingEdge = FEdge.SelectedValue is FeedEdge fe ? fe : FeedEdge.ShortEdge,
        TopEdgeDirection = FTop.Text.Trim(),
        Flap = FFlap.Text.Trim(),
        DriverOrientation = FOrient.Text.Trim(),
        PrintSideUp = FUp.IsChecked == true,
        IsEnvelope = FEnvelope.IsChecked == true,
        Note = FNote.Text.Trim(),
        Source = FSource.Text.Trim(),
    };

    private void Feed_Changed(object sender, RoutedEventArgs e)
    {
        if (!_loading && IsLoaded) UpdateGuide();
    }

    private void UpdateGuide()
    {
        var f = ReadFeed();
        Guide.Feed = f;
        Guide.DocumentRotation = PRotation.SelectedItem is int r ? r : 0;
        var kind = PDoc.SelectedValue as DocumentKind?;
        var size = kind switch
        {
            DocumentKind.Envelope => EnvelopeSizes.Find("C5")!.Landscape,
            DocumentKind.PostingReceipt => BuiltInTemplates.PostingReceipt().Size,
            DocumentKind.InternationalReturnReceipt => BuiltInTemplates.Cn07().Size,
            _ => new SizeMm(210, 297),
        };
        Guide.SheetSize = PrintDocumentBuilder.PhysicalSize(size, Guide.DocumentRotation);
        FeedSummary.Text = f.Summary();
    }

    private PrintProfile? ReadProfile()
    {
        if (_profile == null) return null;
        var name = PName.Text.Trim();
        if (name.Length == 0) { ProfileStatus.Text = "Adjon nevet a profilnak."; return null; }
        _profile.Name = name;
        _profile.PrinterName = (PPrinter.SelectedItem as PrinterInfo)?.Name ?? _profile.PrinterName;
        var bin = PBin.SelectedItem as InputBinOption;
        _profile.InputBin = bin?.Key ?? "";
        _profile.TrayDisplayName = PTrayName.Text.Trim().Length > 0 ? PTrayName.Text.Trim() : bin?.DisplayName ?? "";
        _profile.MediaType = PMedia.Text.Trim();
        _profile.RotationDeg = PRotation.SelectedItem is int r ? r : 0;
        _profile.Copies = int.TryParse(PCopies.Text, out var c) ? Math.Clamp(c, 1, 99) : 1;
        _profile.PrePrinted = PPrePrinted.IsChecked == true;
        _profile.Duplex = PDuplex.IsChecked == true;
        _profile.Color = PColor.IsChecked == true;
        _profile.ForDocument = PDoc.SelectedValue as DocumentKind?;
        _profile.Feed = ReadFeed();
        return _profile;
    }

    private void SaveProfile_Click(object sender, RoutedEventArgs e)
    {
        var old = (ProfileList.SelectedItem as PrintProfile)?.Name;
        var p = ReadProfile();
        if (p == null) return;
        if (old != null && old != p.Name)
        {
            App.Services.PrintProfiles.Delete(old);
            var s = App.Services.Settings;
            foreach (var k in s.ProfileForDocument.Where(kv => kv.Value == old).Select(kv => kv.Key).ToList()) s.ProfileForDocument[k] = p.Name;
            App.Services.SaveSettings(s);
        }
        App.Services.PrintProfiles.Save(p.Name, p);
        LoadProfiles(p.Name);
        LoadAssignments();
        ProfileStatus.Text = "Mentve.";
    }

    private void NewProfile_Click(object sender, RoutedEventArgs e)
    {
        var printer = (PrinterList.SelectedItem as PrinterInfo)?.Name ?? SimulatedPrintBackend.PrinterName;
        var p = GenericProfiles.Envelope(printer);
        p.Name = $"Új profil ({DateTime.Now:HHmmss})";
        App.Services.PrintProfiles.Save(p.Name, p);
        LoadProfiles(p.Name);
        LoadAssignments();
    }

    private void Xerox_Click(object sender, RoutedEventArgs e)
    {
        var printer = (PrinterList.SelectedItem as PrinterInfo)?.Name ?? "";
        var menu = new ContextMenu();
        void Add(string title, Func<PrintProfile> make)
        {
            var mi = new MenuItem { Header = title };
            mi.Click += async (_, _) =>
            {
                var p = make();
                // A valódi nyomtató tálcakulcsának előválasztása (kézi adagoló / 1. tálca) a meghajtó kínálatából.
                if (printer.Length > 0 && printer != SimulatedPrintBackend.PrinterName)
                {
                    var caps = await Task.Run(() => App.Services.Printer.GetCapabilities(printer));
                    string[] words = p.TrayDisplayName.StartsWith("Kézi", StringComparison.Ordinal) ? new[] { "Bypass", "Manual", "MPF" }
                        : p.TrayDisplayName.StartsWith("1.", StringComparison.Ordinal) ? new[] { "Tray1", "Tray 1" } : Array.Empty<string>();
                    var bin = caps.InputBins.FirstOrDefault(b => words.Any(w => b.DisplayName.Contains(w, StringComparison.OrdinalIgnoreCase) || b.Key.Contains(w, StringComparison.OrdinalIgnoreCase)));
                    if (bin != null) p.InputBin = bin.Key;
                }
                if (printer.Length == 0 || printer == SimulatedPrintBackend.PrinterName)
                    MessageBox.Show(Window.GetWindow(this), "A profil a kijelölt nyomtatóhoz készül. Ha a Xerox még nincs kijelölve, a profilban utólag választhatja ki.", "Xerox előbeállítás");
                App.Services.PrintProfiles.Save(p.Name, p);
                LoadProfiles(p.Name);
                LoadAssignments();
            };
            menu.Items.Add(mi);
        }
        Add("Feladóvevény – kézi adagoló, előnyomtatott", () => XeroxVersaLinkC7125.PostingReceiptProfile(printer));
        Add("Boríték – kézi adagoló (C6, DL, C5)", () => XeroxVersaLinkC7125.EnvelopeProfile(printer));
        Add("Boríték – opcionális borítéktálca", () => XeroxVersaLinkC7125.EnvelopeProfile(printer, envelopeTray: true));
        Add("CN 07 tértivevény – kézi adagoló", () => XeroxVersaLinkC7125.Cn07Profile(printer));
        Add("A4 sima papír (címirat, etikett, tesztoldal)", () => XeroxVersaLinkC7125.PlainA4Profile(printer));
        menu.PlacementTarget = (UIElement)sender;
        menu.IsOpen = true;
    }

    private void DeleteProfile_Click(object sender, RoutedEventArgs e)
    {
        if (ProfileList.SelectedItem is not PrintProfile p) return;
        if (MessageBox.Show(Window.GetWindow(this), $"Törli a(z) „{p.Name}” profilt?", "Profil törlése", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        App.Services.PrintProfiles.Delete(p.Name);
        var s = App.Services.Settings;
        foreach (var k in s.ProfileForDocument.Where(kv => kv.Value == p.Name).Select(kv => kv.Key).ToList()) s.ProfileForDocument.Remove(k);
        App.Services.SaveSettings(s);
        LoadProfiles();
        LoadAssignments();
    }

    private async void TestPrint_Click(object sender, RoutedEventArgs e)
    {
        var p = ReadProfile();
        if (p == null) return;
        var kind = p.ForDocument ?? DocumentKind.CalibrationPage;
        var sheet = kind switch
        {
            DocumentKind.Envelope => EnvelopeSizes.Find("DL")!.Landscape,
            DocumentKind.PostingReceipt => BuiltInTemplates.PostingReceipt().Size,
            DocumentKind.InternationalReturnReceipt => BuiltInTemplates.Cn07().Size,
            _ => new SizeMm(210, 297),
        };
        var t = BuiltInTemplates.CalibrationPage(sheet);
        var doc = App.Services.Documents.PrepareTemplate(t, new DocumentData(), RenderLayers.Print);
        var steps = new List<PrintStep> { new() { Title = $"Tesztoldal {sheet.Width:0.#} × {sheet.Height:0.#} mm", Document = doc with { Kind = DocumentKind.CalibrationPage }, Profile = p } };
        new PrintAllWindow(steps) { Owner = Window.GetWindow(this), Title = "Próbanyomat" }.ShowDialog();
        await Task.CompletedTask;
    }

    // ------------------------------------------------------------------ hozzárendelés

    private void LoadAssignments()
    {
        var names = App.Services.PrintProfiles.All().Select(x => x.Name).ToList();
        var s = App.Services.Settings;
        var rows = new[] { DocumentKind.Envelope, DocumentKind.PostingReceipt, DocumentKind.InternationalReturnReceipt, DocumentKind.WindowInsert, DocumentKind.Label }
            .Select(k => new AssignRow
            {
                Kind = k, Label = DocumentNames.Display(k),
                Options = new[] { Default }.Concat(names).ToList(),
                Selected = s.ProfileForDocument.TryGetValue(k.ToString(), out var n) && names.Contains(n) ? n : Default,
            }).ToList();
        _loading = true;
        AssignList.ItemsSource = rows;
        _loading = false;
    }

    private void Assign_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || (sender as FrameworkElement)?.DataContext is not AssignRow row) return;
        var s = App.Services.Settings;
        if (row.Selected == Default) s.ProfileForDocument.Remove(row.Kind.ToString());
        else s.ProfileForDocument[row.Kind.ToString()] = row.Selected;
        App.Services.SaveSettings(s);
    }

    // ------------------------------------------------------------------ kalibráció

    private sealed record CalibrationItem(CalibrationKey Key, CalibrationProfile Profile, DateTime Updated)
    {
        public override string ToString() =>
            $"{Key}\n   X {Profile.OffsetXMm:+0.0;-0.0} mm, Y {Profile.OffsetYMm:+0.0;-0.0} mm, arány {Profile.ScaleX:0.000}/{Profile.ScaleY:0.000}, {Profile.RotationDeg:0.00}° – {Updated:yyyy.MM.dd}";
    }

    private void LoadCalibrations() =>
        CalibrationList.ItemsSource = App.Services.Calibrations.All().Select(c => new CalibrationItem(c.Key, c.Profile, c.Updated)).ToList();

    private void DeleteCalibration_Click(object sender, RoutedEventArgs e)
    {
        if (CalibrationList.SelectedItem is not CalibrationItem c) return;
        if (MessageBox.Show(Window.GetWindow(this), $"Törli ezt a kalibrációt?\n\n{c.Key}", "Kalibráció törlése", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        App.Services.Calibrations.Delete(c.Key);
        LoadCalibrations();
    }

    private void Calibrate_Click(object sender, RoutedEventArgs e)
    {
        new CalibrationWindow(ProfileList.SelectedItem as PrintProfile) { Owner = Window.GetWindow(this) }.ShowDialog();
        LoadCalibrations();
    }
}
