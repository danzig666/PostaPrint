using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using PostaPrint.App.ViewModels;
using PostaPrint.Core.Model;
using PostaPrint.Data;
using PostaPrint.Integrations;

namespace PostaPrint.App.Views;

public sealed class TrackingRow(TrackingIdEntry e, string? usedBy)
{
    public TrackingIdEntry Entry { get; } = e;
    public string Formatted => TrackingNumbers.Format(Entry.Number);
    public string Format => Entry.Format == nameof(TrackingFormat.Domestic16) ? "Belföldi (16)" : Entry.Format == nameof(TrackingFormat.UpuS10) ? "Nemzetközi (S10)" : Entry.Format;
    public string Source => Entry.Source;
    public string Imported => Entry.ImportedAt.ToString("yyyy.MM.dd");
    public string Used => Entry.UsedAt is { } d ? $"{d:yyyy.MM.dd} {usedBy}" : "";
}

/// <summary>Importált küldeményazonosítók nyilvántartása (felhasznált / szabad), ePostakönyv-hivatkozások, igazolás-import.</summary>
public partial class TrackingPage : UserControl, IPage
{
    public TrackingPage()
    {
        InitializeComponent();
        UsedFilter.ItemsSource = new[] { new Choice<bool?>(false, "Felhasználatlan"), new Choice<bool?>(true, "Felhasznált"), new Choice<bool?>(null, "Mind") };
        UsedFilter.SelectedIndex = 0;
    }

    void IPage.OnShown() => Reload();

    private void Filter_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (IsLoaded) Reload();
    }

    private void Reload()
    {
        var used = (UsedFilter.SelectedItem as Choice<bool?>)?.Value;
        var list = App.Services.TrackingIds.List(used);
        var owners = new Dictionary<long, string>();
        foreach (var id in list.Where(x => x.UsedByShipment != null).Select(x => x.UsedByShipment!.Value).Distinct().Take(2000))
            if (App.Services.Shipments.Get(id) is { } s) owners[id] = $"{s.InternalId} – {s.Recipient.Name}";
        Grid.ItemsSource = list.Select(e => new TrackingRow(e, e.UsedByShipment is long sid ? owners.GetValueOrDefault(sid) : null)).ToList();
        var all = App.Services.TrackingIds.List();
        CountText.Text = $"Összesen {all.Count} importált azonosító, ebből szabad: {all.Count(x => x.UsedAt == null && x.UsedByShipment == null)}.";
    }

    private void Report(TrackingImportResult r)
    {
        ImportResult.Text = $"Új: {r.Added}, már szerepelt: {r.Duplicates}, érvénytelen: {r.Invalid}." +
                            (r.Messages.Count > 0 ? "\n" + string.Join("\n", r.Messages.Take(10)) + (r.Messages.Count > 10 ? "\n…" : "") : "");
        Reload();
    }

    private void ImportText_Click(object sender, RoutedEventArgs e)
    {
        // Érvénytelen jelöltek is megjelenjenek a jelentésben: a szövegből szóközös tagolással is keresünk.
        var tokens = PasteBox.Text.Split(new[] { '\n', '\r', ';', ',', '\t' }, StringSplitOptions.RemoveEmptyEntries).Select(t => t.Trim()).Where(t => t.Length > 0).ToList();
        var valid = TrackingIdImporter.FromText(PasteBox.Text);
        var candidates = valid.Concat(tokens.Where(t => !valid.Contains(TrackingNumbers.Normalize(t)) && TrackingNumbers.Normalize(t).Length is >= 13 and <= 16)).ToList();
        Report(App.Services.TrackingIds.Import(candidates, SourceBox.Text.Trim().Length > 0 ? SourceBox.Text.Trim() : "Kézi beillesztés"));
    }

    private void ImportFile_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = "Azonosítókat tartalmazó fájl (*.txt;*.csv;*.xlsx;*.pdf)|*.txt;*.csv;*.tsv;*.xlsx;*.xlsm;*.pdf|Minden fájl|*.*", Multiselect = true };
        if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
        int added = 0, dup = 0, invalid = 0;
        var msgs = new List<string>();
        foreach (var f in dlg.FileNames)
        {
            try
            {
                var ids = TrackingIdImporter.FromFile(f);
                if (ids.Count == 0) msgs.Add($"{Path.GetFileName(f)}: nem található azonosító (képként tárolt PDF-ből nem olvasható).");
                var r = App.Services.TrackingIds.Import(ids, Path.GetFileName(f));
                added += r.Added; dup += r.Duplicates; invalid += r.Invalid; msgs.AddRange(r.Messages);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or NotSupportedException or UnauthorizedAccessException)
            {
                msgs.Add($"{Path.GetFileName(f)}: {ex.Message}");
            }
        }
        Report(new TrackingImportResult(added, dup, invalid, msgs));
    }

    private List<TrackingIdEntry> Selected => Grid.SelectedItems.OfType<TrackingRow>().Select(r => r.Entry).ToList();

    private void Unuse_Click(object sender, RoutedEventArgs e)
    {
        var list = Selected.Where(x => x.UsedAt != null || x.UsedByShipment != null).ToList();
        if (list.Count == 0) return;
        if (list.Any(x => x.UsedByShipment != null) &&
            MessageBox.Show(Window.GetWindow(this), "Egyes azonosítók küldeményhez vannak rendelve. A küldemény azonosítója megmarad, csak a nyilvántartás jelölése változik. Folytatja?",
                "Azonosítók", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        foreach (var x in list) App.Services.TrackingIds.MarkUnused(x.Number);
        Reload();
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        var list = Selected.Where(x => x.UsedByShipment == null).ToList();
        if (list.Count == 0) return;
        if (MessageBox.Show(Window.GetWindow(this), $"{list.Count} azonosító törlése a nyilvántartásból?", "Törlés", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        foreach (var x in list) App.Services.TrackingIds.Delete(x.Id);
        Reload();
    }

    private void Track_Click(object sender, RoutedEventArgs e)
    {
        foreach (var x in Selected.Take(5)) ShipmentPage.OpenUrl(TrackingNumbers.TrackingUrl(x.Number));
    }

    private void Epk_Click(object sender, RoutedEventArgs e) => ShipmentPage.OpenUrl(PostaLinks.EPostakonyv);
    private void EpkHelp_Click(object sender, RoutedEventArgs e) => ShipmentPage.OpenUrl(PostaLinks.EPostakonyvHelp);
    private void EfjPage_Click(object sender, RoutedEventArgs e) => ShipmentPage.OpenUrl(PostaLinks.EfjBusinessPage);

    private void Proofs_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "Kézbesítési igazolások (PDF) mappája" };
        if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
        int matched = 0, unmatched = 0, already = 0;
        var notes = new List<string>();
        foreach (var f in Directory.EnumerateFiles(dlg.FolderName, "*.pdf"))
        {
            var number = ProofOfDeliveryMatcher.FindTrackingNumber(f);
            var s = number == null ? null : App.Services.Shipments.FindByTracking(number);
            if (s == null) { unmatched++; notes.Add($"{Path.GetFileName(f)}: {(number == null ? "nincs felismerhető azonosító" : $"{number} – nincs ilyen küldemény")}"); continue; }
            if (s.ProofOfDeliveryPath.Length > 0 && File.Exists(s.ProofOfDeliveryPath)) { already++; continue; }
            s.ProofOfDeliveryPath = RegisterPage.CopyProof(f, s);
            if (s.Status < ShipmentStatus.Delivered) { s.Status = ShipmentStatus.Delivered; s.DeliveredAt ??= File.GetLastWriteTime(f).Date; }
            App.Services.Shipments.Save(s);
            matched++;
        }
        ProofResult.Text = $"Hozzárendelve: {matched}, már volt igazolás: {already}, nem azonosítható: {unmatched}." +
                           (notes.Count > 0 ? "\n" + string.Join("\n", notes.Take(15)) : "");
        App.Services.NotifyDataChanged("shipments");
    }
}
