using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using PostaPrint.App.Services;
using PostaPrint.App.ViewModels;
using PostaPrint.Core.Model;
using PostaPrint.Core.Text;
using PostaPrint.Data;
using PostaPrint.Integrations;

namespace PostaPrint.App.Views;

public sealed record BatchItem(string Id, int Count, int Printed, DateTime Created, string Project)
{
    public string Title => $"{Created:yyyy.MM.dd HH:mm} – {Count} db";
    public string Subtitle => $"{(Project.Length > 0 ? Project + " • " : "")}nyomtatva: {Printed}/{Count}";
}

/// <summary>
/// Tömeges levelezés: címlista (Excel/CSV vagy címjegyzék) → ellenőrzés, kizárás → küldemények kötegben →
/// csoportos nyomtatás (folytatható), PDF-export, etikettív, feladójegyzék.
/// </summary>
public partial class BulkPage : UserControl, IPage
{
    private List<ImportRowView> _rows = new();
    private string _source = "";

    public BulkPage()
    {
        InitializeComponent();
        KindBox.ItemsSource = ShipmentViewModel.Kinds;
        KindBox.SelectedValue = ShipmentKind.Registered;
        EnvelopeBox.ItemsSource = ShipmentViewModel.Envelopes.Where(e => e.Value != "EGYEDI").ToList();
        EnvelopeBox.SelectedValue = "DL";
        var cats = new List<Choice<RecipientCategory?>> { new(null, "Minden kategória") };
        cats.AddRange(Enum.GetValues<RecipientCategory>().Select(c => new Choice<RecipientCategory?>(c, RecipientCategoryNames.Display(c))));
        BookCategory.ItemsSource = cats;
        BookCategory.SelectedIndex = 0;
    }

    void IPage.OnShown()
    {
        var senders = App.Services.Senders.GetAll();
        var sel = (SenderBox.SelectedItem as SenderProfile)?.Id ?? App.Services.Settings.LastSenderId;
        SenderBox.ItemsSource = senders;
        SenderBox.SelectedItem = senders.FirstOrDefault(s => s.Id == sel) ?? senders.FirstOrDefault();
        if (SenderBox.SelectedItem is SenderProfile sp) EnvelopeBox.SelectedValue = EnvelopeSizes.Find(sp.DefaultEnvelope)?.Code ?? "DL";
        LoadBatches();
    }

    // ------------------------------------------------------------------ előkészítés

    private void LoadFile_Click(object sender, RoutedEventArgs e)
    {
        var w = new ImportWindow(saveToAddressBook: false) { Owner = Window.GetWindow(this) };
        if (w.ShowDialog() != true) return;
        _source = w.SourceName;
        SetRows(w.Result.ToList());
    }

    private void LoadBook_Click(object sender, RoutedEventArgs e)
    {
        var q = new RecipientQuery
        {
            Category = (BookCategory.SelectedItem as Choice<RecipientCategory?>)?.Value,
            FavoritesOnly = BookFavorites.IsChecked == true,
            Limit = 100000,
        };
        var list = App.Services.Recipients.Search(q);
        _source = "Címjegyzék";
        SetRows(list.Select((r, i) => new ImportRow { RowNumber = i + 1, Recipient = r, ExistingRecipientId = r.Id }).ToList());
    }

    private void SetRows(List<ImportRow> rows)
    {
        foreach (var r in rows)
        {
            r.Issues.Clear();
            r.Issues.AddRange(AddressValidator.Validate(r.Recipient.PrimaryAddress));
            if (string.IsNullOrWhiteSpace(r.Recipient.Name)) r.Issues.Add(new ValidationIssue(Severity.Error, "Hiányzó név."));
        }
        _rows = rows.Select(r => new ImportRowView(r)).ToList();
        RowsGrid.ItemsSource = _rows;
        SourceText.Text = $"{_source}: {rows.Count} sor";
        UpdateRowsSummary();
    }

    private void UpdateRowsSummary() =>
        RowsSummary.Text = $"{_rows.Count} sor, kijelölve: {_rows.Count(r => r.Include)}, hibás: {_rows.Count(r => r.Row.HasErrors)}, ismétlődő: {_rows.Count(r => r.Row.IsDuplicateInFile)}.";

    private void All_Click(object sender, RoutedEventArgs e) { foreach (var r in _rows) r.Include = true; UpdateRowsSummary(); }
    private void None_Click(object sender, RoutedEventArgs e) { foreach (var r in _rows) r.Include = false; UpdateRowsSummary(); }
    private void ExcludeErrors_Click(object sender, RoutedEventArgs e) { foreach (var r in _rows.Where(r => r.Row.HasErrors)) r.Include = false; UpdateRowsSummary(); }

    private void Create_Click(object sender, RoutedEventArgs e)
    {
        var selected = _rows.Where(r => r.Include).Select(r => r.Row).ToList();
        if (selected.Count == 0) { MessageBox.Show(Window.GetWindow(this), "Nincs kijelölt sor."); return; }
        if (SenderBox.SelectedItem is not SenderProfile senderProfile) { MessageBox.Show(Window.GetWindow(this), "Válasszon feladót."); return; }
        if (selected.Any(r => r.HasErrors) &&
            MessageBox.Show(Window.GetWindow(this), $"{selected.Count(r => r.HasErrors)} kijelölt sor hibás. Létrehozza ezeket is?", "Tömeges levelezés", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        var batch = $"B{DateTime.Now:yyyyMMddHHmmss}";
        var baseKind = KindBox.SelectedValue is ShipmentKind k ? k : ShipmentKind.Registered;
        var extras = PostalServices.None;
        if (Priority.IsChecked == true) extras |= PostalServices.Priority;
        if (Personal.IsChecked == true) extras |= PostalServices.PersonalDelivery;
        if (Eproof.IsChecked == true) extras |= PostalServices.ElectronicProof;
        var created = 0;
        var problems = new List<string>();
        foreach (var r in selected)
        {
            var a = r.Recipient.PrimaryAddress;
            var kind = baseKind;
            if (r.Extra.TryGetValue(ImportField.ShipmentKind, out var kindText) && kindText.Length > 0)
                kind = ParseKind(kindText, a.IsDomestic) ?? baseKind;
            else if (!a.IsDomestic && kind is ShipmentKind.Registered) kind = ShipmentKind.InternationalRegistered;
            else if (!a.IsDomestic && kind is ShipmentKind.RegisteredReturnReceipt) kind = ShipmentKind.InternationalReturnReceipt;
            var s = new Shipment
            {
                SenderId = senderProfile.Id,
                Sender = senderProfile.Clone(),
                Recipient = new RecipientSnapshot { RecipientId = r.ExistingRecipientId, Name = r.Recipient.Name, Department = r.Recipient.Department, ContactName = r.Recipient.ContactName, Address = a.Clone() },
                Kind = kind,
                Services = ServiceRules.ServicesFor(kind, extras),
                EnvelopeCode = r.Extra.TryGetValue(ImportField.EnvelopeSize, out var env) && EnvelopeSizes.Resolve(env.Trim().ToUpperInvariant()) is { } es ? es.Code : (string)EnvelopeBox.SelectedValue,
                EnvelopeOptions = new EnvelopeOptions { Window = WindowEnv.IsChecked == true, ShowSender = ShowSender.IsChecked == true, ShowLogo = ShowLogo.IsChecked == true, ShowPostalMarks = ShowMarks.IsChecked == true },
                ProjectName = r.Extra.GetValueOrDefault(ImportField.Project, "") is { Length: > 0 } p ? p : ProjectBox.Text.Trim(),
                FileNumber = r.Extra.GetValueOrDefault(ImportField.FileNumber, "") is { Length: > 0 } fn ? fn : FileNumberBox.Text.Trim(),
                InternalReference = r.Extra.GetValueOrDefault(ImportField.InternalReference, ""),
                TrackingNumber = TrackingNumbers.Normalize(r.Extra.GetValueOrDefault(ImportField.TrackingNumber, "")),
                ProofEmail = senderProfile.ProofEmail,
                BatchId = batch,
                Status = ShipmentStatus.ReadyToPrint,
            };
            if (s.TrackingNumber.Length == 0 && AssignIds.IsChecked == true && ServiceRules.IsBooked(s.Kind))
                s.TrackingNumber = App.Services.TrackingIds.NextUnused(
                    s.Kind is ShipmentKind.InternationalRegistered or ShipmentKind.InternationalReturnReceipt ? TrackingFormat.UpuS10 : TrackingFormat.Domestic16) ?? "";
            try
            {
                App.Services.Shipments.Save(s);
                if (s.TrackingNumber.Length > 0) App.Services.TrackingIds.MarkUsed(s.TrackingNumber, s.Id);
                if (s.Recipient.RecipientId is long rid) App.Services.Recipients.MarkUsed(rid);
                created++;
            }
            catch (DuplicateTrackingException ex) { problems.Add($"{s.Recipient.Name}: {ex.Message}"); }
        }
        App.Services.NotifyDataChanged("shipments");
        MessageBox.Show(Window.GetWindow(this), $"{created} küldemény létrehozva a(z) {batch} kötegben." + (problems.Count > 0 ? "\n\nKihagyva:\n" + string.Join("\n", problems.Take(20)) : ""), "Tömeges levelezés");
        LoadBatches(batch);
        BatchesTab.IsSelected = true;
    }

    private static ShipmentKind? ParseKind(string text, bool domestic)
    {
        var k = TextNormalizer.SearchKey(text);
        if (k.Contains("hivatalos")) return ShipmentKind.OfficialDocument;
        if (k.Contains("terti")) return domestic ? ShipmentKind.RegisteredReturnReceipt : ShipmentKind.InternationalReturnReceipt;
        if (k.Contains("ajanl")) return domestic ? ShipmentKind.Registered : ShipmentKind.InternationalRegistered;
        if (k.Contains("kozonseges") || k.Contains("sima")) return ShipmentKind.Ordinary;
        return null;
    }

    // ------------------------------------------------------------------ kötegek

    private void LoadBatches(string? select = null)
    {
        var all = App.Services.Shipments.Search(new ShipmentQuery { Limit = 100000 }).Where(s => s.BatchId.Length > 0).ToList();
        var batches = all.GroupBy(s => s.BatchId).Select(g => new BatchItem(g.Key, g.Count(),
                g.Count(s => s.Status >= ShipmentStatus.SentToQueue), g.Min(s => s.CreatedAt), g.Select(s => s.ProjectName).FirstOrDefault(p => p.Length > 0) ?? ""))
            .OrderByDescending(b => b.Created).ToList();
        var current = select ?? (BatchList.SelectedItem as BatchItem)?.Id;
        BatchList.ItemsSource = batches;
        BatchList.SelectedItem = batches.FirstOrDefault(b => b.Id == current) ?? batches.FirstOrDefault();
    }

    private List<Shipment> BatchShipments()
    {
        if (BatchList.SelectedItem is not BatchItem b) return new();
        var list = App.Services.Shipments.Search(new ShipmentQuery { BatchId = b.Id, Limit = 100000 }).OrderBy(s => s.Id).ToList();
        return OnlyUnprinted.IsChecked == true ? list.Where(s => s.Status < ShipmentStatus.SentToQueue).ToList() : list;
    }

    private void BatchList_SelectionChanged(object sender, SelectionChangedEventArgs e) => ShowBatch();
    private void OnlyUnprinted_Click(object sender, RoutedEventArgs e) => ShowBatch();

    private void ShowBatch()
    {
        var list = BatchShipments();
        BatchGrid.ItemsSource = list.Select(s => new ShipmentRow(s)).ToList();
        BatchSummary.Text = BatchList.SelectedItem is BatchItem b ? $"{b.Id}: {list.Count} tétel látható (összesen {b.Count}, nyomtatva {b.Printed})." : "";
    }

    private List<Shipment> Targets()
    {
        var selected = BatchGrid.SelectedItems.OfType<ShipmentRow>().Select(r => r.Shipment).ToList();
        return selected.Count > 0 ? selected : BatchShipments();
    }

    private void PrintBatch_Click(object sender, RoutedEventArgs e)
    {
        var list = Targets();
        if (list.Count == 0) { MessageBox.Show(Window.GetWindow(this), "Nincs nyomtatandó tétel ebben a kötegben."); return; }
        var kinds = list.SelectMany(s => App.Services.Documents.RequiredKinds(s)).Distinct().OrderBy(k => k).ToList();
        var steps = ShipmentPage.BuildSteps(list, kinds);
        var w = new PrintAllWindow(steps) { Owner = Window.GetWindow(this), Title = $"Csoportos nyomtatás – {list.Count} küldemény" };
        w.ShowDialog();
        // Csak azok a küldemények kapnak új állapotot, amelyeknek minden lépése elkészült.
        var done = list.Where(s => w.Steps.Where(st => st.ShipmentIds.Contains(s.Id)).All(st => st.Done) && w.Steps.Any(st => st.ShipmentIds.Contains(s.Id) && st.Outcome != null)).ToList();
        ShipmentPage.AfterPrint(done, w);
        LoadBatches();
        ShowBatch();
    }

    private void PdfBatch_Click(object sender, RoutedEventArgs e)
    {
        var list = Targets();
        if (list.Count == 0) return;
        var choice = MessageBox.Show(Window.GetWindow(this), "Egyetlen PDF-fájlba exportálja a köteget?\n\nIgen: egy fájl (minden dokumentum)\nNem: küldeményenként külön fájl", "PDF-export",
            MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        if (choice == MessageBoxResult.Cancel) return;
        var docs = App.Services.Documents;
        if (choice == MessageBoxResult.Yes)
        {
            var dlg = new SaveFileDialog { Filter = "PDF (*.pdf)|*.pdf", FileName = $"{DateTime.Today:yyyy-MM-dd}_{(BatchList.SelectedItem as BatchItem)?.Id}_{list.Count}db.pdf", InitialDirectory = docs.DefaultPdfDirectory(null) };
            if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
            var parts = list.SelectMany(s => docs.RequiredKinds(s).Select(k => (docs.Prepare(s, k, DocumentService.LayersFor(PdfExportMode.Full, k)), DocumentService.LayersFor(PdfExportMode.Full, k))));
            docs.SavePdf(parts, dlg.FileName, "PostaPrint köteg");
            ShipmentPage.OpenFile(dlg.FileName);
        }
        else
        {
            var dlg = new OpenFolderDialog { Title = "Célkönyvtár", InitialDirectory = docs.DefaultPdfDirectory(null) };
            if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
            foreach (var s in list)
            {
                var file = FileNameTemplate.MakeUnique(dlg.FolderName, docs.SuggestFileName(s, DocumentKind.Envelope).Replace("_Boritek", "_Kuldemeny"));
                docs.ExportShipmentPdf(s, docs.RequiredKinds(s), PdfExportMode.Full, file);
                s.Documents.Add(new ShipmentDocumentRef { Kind = DocumentKind.Custom, FilePath = file });
                App.Services.Shipments.Save(s);
            }
            ShipmentPage.OpenUrl(dlg.FolderName);
        }
    }

    private void Labels_Click(object sender, RoutedEventArgs e)
    {
        var list = Targets();
        if (list.Count == 0) return;
        new LabelSheetWindow(list) { Owner = Window.GetWindow(this) }.ShowDialog();
    }

    private void PostingList_Click(object sender, RoutedEventArgs e)
    {
        var list = Targets();
        if (list.Count == 0) return;
        var dlg = new SaveFileDialog { Filter = "Excel (*.xlsx)|*.xlsx|CSV (*.csv)|*.csv", FileName = $"feladojegyzek_{DateTime.Today:yyyy-MM-dd}_{list.Count}db.xlsx" };
        if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
        PostingListExporter.Export(dlg.FileName, list);
        BatchSummary.Text = $"Feladójegyzék mentve: {dlg.FileName}";
    }

    private void Posted_Click(object sender, RoutedEventArgs e)
    {
        var list = Targets();
        if (list.Count == 0) return;
        if (MessageBox.Show(Window.GetWindow(this), $"{list.Count} küldemény jelölése feladottként (mai dátummal)?", "Feladva", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        foreach (var s in list) { s.Status = ShipmentStatus.Posted; s.PostedAt = DateTime.Today; App.Services.Shipments.Save(s); }
        App.Services.NotifyDataChanged("shipments");
        LoadBatches();
        ShowBatch();
    }
}
