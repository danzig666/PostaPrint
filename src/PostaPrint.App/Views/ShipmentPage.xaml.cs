using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
using PostaPrint.App.Services;
using PostaPrint.App.ViewModels;
using PostaPrint.Core.Model;
using PostaPrint.Data;
using PostaPrint.Printing;
using PostaPrint.Rendering;

namespace PostaPrint.App.Views;

public sealed record RecipientHit(Recipient Recipient, PostalAddress Address)
{
    public string Star => Recipient.IsFavorite ? "★ " : "";
    public string Title => Recipient.DisplayName;
    public string Subtitle => Address.OneLine();
}

public partial class ShipmentPage : UserControl, IPage, IUnsavedChanges
{
    private const RenderLayers AllLayers = RenderLayers.Preview | RenderLayers.NonPrintable;
    private readonly ShipmentViewModel _vm = new();
    private readonly DispatcherTimer _previewTimer;
    private readonly DispatcherTimer _searchTimer;
    private readonly bool _envelopeOnly;

    public ShipmentPage(bool envelopeOnly = false)
    {
        InitializeComponent();
        _envelopeOnly = envelopeOnly;
        DataContext = _vm;
        _previewTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
        _previewTimer.Tick += (_, _) => { _previewTimer.Stop(); RefreshPreview(); };
        _searchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
        _searchTimer.Tick += (_, _) => { _searchTimer.Stop(); RunSearch(); };
        _vm.Changed += (_, _) => { _previewTimer.Stop(); _previewTimer.Start(); };
        if (envelopeOnly)
        {
            TabReceipt.Visibility = TabReturn.Visibility = TabAll.Visibility = Visibility.Collapsed;
        }
        LoadSenders();
        NewShipment();
        App.Services.DataChanged += (_, what) => { if (what == "senders") Dispatcher.BeginInvoke(ReloadSenders); };
        App.Services.SettingsChanged += (_, _) => Dispatcher.BeginInvoke(RefreshPreview);
    }

    public bool HasUnsavedChanges => _vm.IsDirty && !string.IsNullOrWhiteSpace(_vm.RecipientName);
    public string UnsavedDescription => $"{(_envelopeOnly ? "Borítéknyomtatás" : "Új küldemény")}: a küldemény nincs mentve.";

    private void LoadSenders()
    {
        _vm.Senders.Clear();
        foreach (var s in App.Services.Senders.GetAll()) _vm.Senders.Add(s);
    }

    private void ReloadSenders()
    {
        var id = _vm.Shipment.SenderId;
        LoadSenders();
        _vm.SelectedSender = _vm.Senders.FirstOrDefault(s => s.Id == id) ?? _vm.Senders.FirstOrDefault();
    }

    void IPage.OnShown() => RefreshPreview();

    // ------------------------------------------------------------------ új / betöltés

    private void NewShipment()
    {
        var settings = App.Services.Settings;
        var sender = _vm.Senders.FirstOrDefault(s => s.Id == settings.LastSenderId) ?? _vm.Senders.FirstOrDefault();
        var s = new Shipment();
        if (sender != null)
        {
            s.SenderId = sender.Id;
            s.Sender = sender.Clone();
            s.EnvelopeCode = sender.DefaultEnvelope;
            s.Kind = _envelopeOnly ? ShipmentKind.Ordinary : sender.DefaultShipmentKind;
            s.Services = ServiceRules.ServicesFor(s.Kind, sender.DefaultServices);
            s.ProofEmail = sender.ProofEmail;
        }
        _vm.Load(s);
        SearchBox.Text = "";
        StatusText.Text = "";
        TabEnvelope.IsChecked = true;
        RefreshPreview();
    }

    /// <summary>Meglévő küldemény megnyitása (pl. a naplóból).</summary>
    public void Open(Shipment s)
    {
        _vm.Load(s);
        StatusText.Text = $"Megnyitva: {s.InternalId}";
        RefreshPreview();
    }

    /// <summary>Címzett átvétele a címjegyzékből (pl. dupla kattintás).</summary>
    public void UseRecipient(Recipient r, PostalAddress? address)
    {
        _vm.SetRecipient(r, address);
        StatusText.Text = $"Címzett a címjegyzékből: {r.DisplayName}";
    }

    // ------------------------------------------------------------------ előnézet

    private List<DocumentKind> KindsForTab()
    {
        var s = _vm.Shipment;
        var docs = App.Services.Documents.RequiredKinds(s).ToList();
        if (TabEnvelope.IsChecked == true) return new() { s.EnvelopeOptions.Window ? DocumentKind.WindowInsert : DocumentKind.Envelope };
        if (TabReceipt.IsChecked == true) return new() { DocumentKind.PostingReceipt };
        if (TabReturn.IsChecked == true)
            return new() { s.Kind == ShipmentKind.InternationalReturnReceipt ? DocumentKind.InternationalReturnReceipt : DocumentKind.PostingReceipt };
        if (TabLabel.IsChecked == true) return new() { DocumentKind.Label };
        if (s.EnvelopeOptions.Window && !docs.Contains(DocumentKind.Envelope)) docs.Insert(0, DocumentKind.Envelope);
        return docs;
    }

    private void Tab_Checked(object sender, RoutedEventArgs e)
    {
        if (IsLoaded) RefreshPreview();
    }

    private void RefreshPreview()
    {
        if (!IsInitialized) return;
        var s = _vm.Shipment;
        var info = "";
        if (TabReturn.IsChecked == true)
        {
            info = s.Kind == ShipmentKind.InternationalReturnReceipt
                ? "Nemzetközi tértivevény: CN 07 (3000400). A visszaküldési cím a feladói profilból (vagy az eltérő visszaküldési címből) kerül rá."
                : s.Services.HasFlag(PostalServices.ReturnReceipt)
                    ? "Belföldön a tértivevény a feladóvevényen és a borítékon jelölt különszolgáltatás (Ajánlott + Tértivevény). A régi belföldi tértivevénylap már nem használható, ezért a program nem nyomtatja. " +
                      (s.Services.HasFlag(PostalServices.ElectronicProof) ? "Elektronikus kézbesítési igazolás: a megadott e-mail-címre érkezik." : "")
                    : "Ehhez a küldeménytípushoz nem tartozik tértivevény.";
        }
        else if (TabLabel.IsChecked == true)
            info = "Címzett-etikett (70 × 36 mm). Etikettívre nyomtatás a Tömeges levelezés oldalon, a kezdőpozíció megadásával.";
        TabInfo.Text = info;
        TabInfo.Visibility = info.Length > 0 ? Visibility.Visible : Visibility.Collapsed;

        var pages = new List<RenderedPage>();
        var issues = new List<ValidationIssue>(ServiceRules.Validate(s));
        var printBackground = false;
        foreach (var kind in KindsForTab())
        {
            try
            {
                // Hivatalos nyomtatványnál a hátoldal is látszik (a valódi nyomtatvány mindkét oldala).
                var doc = App.Services.Documents.Prepare(s, kind, AllLayers, backSides: kind is DocumentKind.PostingReceipt or DocumentKind.InternationalReturnReceipt);
                pages.AddRange(doc.Rendered.Pages);
                foreach (var i in doc.Rendered.Issues) issues.Add(new ValidationIssue(i.Severity, $"{doc.DisplayName} – {i}"));
                if (kind is DocumentKind.PostingReceipt or DocumentKind.InternationalReturnReceipt) printBackground |= App.Services.Settings.PrintFormsOnBlankPaper;
            }
            catch (Exception ex) when (ex is KeyNotFoundException or NotSupportedException or IOException)
            {
                issues.Add(new ValidationIssue(Severity.Error, $"{DocumentNames.Display(kind)}: {ex.Message}"));
            }
        }
        var missing = KindsForTab().Where(OfficialFormsUi.IsMissing).Distinct().ToList();
        FormsBanner.Visibility = missing.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        FormsBannerText.Text = missing.Count == 0 ? "" :
            $"A(z) {string.Join(", ", missing.Select(k => $"{DocumentNames.Display(k)} ({OfficialFormsUi.FormFor(k)!.Number})"))} hivatalos nyomtatványa nincs letöltve, " +
            "ezért az előnézet csak a kitöltött adatokat mutatja. Letöltés után a valódi nyomtatvány látszik alattuk.";
        Preview.PrintBackground = printBackground;
        Preview.Refresh();
        Preview.Extra = issues.Count(i => i.Severity == Severity.Error) is var err and > 0 ? $"   •   {err} hiba" : "";
        Preview.Pages = pages;
        IssuesList.ItemsSource = IssueLine.From(issues.DistinctBy(i => i.Message).OrderByDescending(i => i.Severity)).ToList();
    }

    /// <summary>Előnézeti fül kiválasztása: boritek, feladoveveny, tertiveveny, etikett, osszes.</summary>
    public void SelectTab(string tab)
    {
        var rb = tab.ToLowerInvariant() switch
        {
            "feladoveveny" => TabReceipt, "tertiveveny" => TabReturn, "etikett" => TabLabel, "osszes" => TabAll, _ => TabEnvelope,
        };
        rb.IsChecked = true;
        RefreshPreview();
    }

    private async void DownloadForms_Click(object sender, RoutedEventArgs e)
    {
        FormsDownloadButton.IsEnabled = false;
        try { await OfficialFormsUi.DownloadMissingAsync(Window.GetWindow(this)); }
        finally { FormsDownloadButton.IsEnabled = true; }
        RefreshPreview();
    }

    // ------------------------------------------------------------------ címzett keresés

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        _searchTimer.Stop();
        _searchTimer.Start();
    }

    private void SearchBox_GotKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (SearchBox.Text.Length == 0) RunSearch();
    }

    private void RunSearch()
    {
        var text = SearchBox.Text.Trim();
        List<Recipient> found;
        if (text.Length == 0)
            found = App.Services.Recipients.Search(new RecipientQuery { Limit = 12, RecentFirst = true });
        else
            found = App.Services.Recipients.Search(new RecipientQuery { Text = text, Limit = 30 });
        var hits = found.SelectMany(r => r.Addresses.Count == 0 ? new[] { new RecipientHit(r, new PostalAddress()) } : r.Addresses.Select(a => new RecipientHit(r, a))).ToList();
        SearchResults.ItemsSource = hits;
        SearchPopup.IsOpen = hits.Count > 0 && SearchBox.IsKeyboardFocusWithin;
        if (hits.Count > 0) SearchResults.SelectedIndex = 0;
    }

    private void SearchBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (!SearchPopup.IsOpen) return;
        if (e.Key == Key.Down) { SearchResults.SelectedIndex = Math.Min(SearchResults.SelectedIndex + 1, SearchResults.Items.Count - 1); e.Handled = true; }
        else if (e.Key == Key.Up) { SearchResults.SelectedIndex = Math.Max(SearchResults.SelectedIndex - 1, 0); e.Handled = true; }
        else if (e.Key == Key.Enter) { PickHit(); e.Handled = true; }
        else if (e.Key == Key.Escape) { SearchPopup.IsOpen = false; e.Handled = true; }
    }

    private void SearchResults_MouseUp(object sender, MouseButtonEventArgs e) => PickHit();

    private void SearchResults_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) PickHit();
    }

    private void PickHit()
    {
        if (SearchResults.SelectedItem is not RecipientHit hit) return;
        _vm.SetRecipient(hit.Recipient, hit.Address);
        SearchPopup.IsOpen = false;
        SearchBox.Text = "";
        StatusText.Text = $"Címzett a címjegyzékből: {hit.Recipient.DisplayName}";
    }

    private void Paste_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new PasteAddressWindow(Clipboard.ContainsText() ? Clipboard.GetText() : "") { Owner = Window.GetWindow(this) };
        if (dlg.ShowDialog() == true && dlg.Result != null)
        {
            _vm.SetParsed(dlg.Result);
            StatusText.Text = "A felismert címet ellenőrizze a mezőkben.";
        }
    }

    private void SaveRecipient_Click(object sender, RoutedEventArgs e) => SaveRecipientToBook(askIfDuplicate: true);

    private long? SaveRecipientToBook(bool askIfDuplicate)
    {
        var snap = _vm.Shipment.Recipient;
        if (string.IsNullOrWhiteSpace(snap.Name)) { StatusText.Text = "A címzett neve üres."; return null; }
        var repo = App.Services.Recipients;
        Recipient r;
        if (snap.RecipientId is long id && repo.Get(id) is { } existing)
        {
            r = existing;
            r.Name = snap.Name; r.Department = snap.Department; r.ContactName = snap.ContactName;
            var idx = r.Addresses.FindIndex(a => DuplicateDetector.SameAddress(a, snap.Address));
            if (idx < 0) r.Addresses.Insert(0, snap.Address.Clone()); else r.Addresses[idx] = snap.Address.Clone();
        }
        else
        {
            r = new Recipient { Name = snap.Name, Department = snap.Department, ContactName = snap.ContactName };
            r.Addresses.Add(snap.Address.Clone());
            var dups = repo.FindDuplicates(r);
            if (dups.Count > 0 && askIfDuplicate)
            {
                var res = MessageBox.Show(Window.GetWindow(this), $"Hasonló címzett már szerepel a címjegyzékben:\n\n{string.Join("\n", dups.Take(5).Select(d => "• " + d.DisplayName + ", " + d.PrimaryAddress.OneLine()))}\n\nIgen: a meglévő frissítése\nNem: új bejegyzés\nMégse: semmi",
                    "Lehetséges ismétlődés", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
                if (res == MessageBoxResult.Cancel) return null;
                if (res == MessageBoxResult.Yes)
                {
                    var d = dups[0];
                    d.Name = r.Name; d.Department = r.Department; d.ContactName = r.ContactName;
                    if (!d.Addresses.Any(a => DuplicateDetector.SameAddress(a, snap.Address))) d.Addresses.Insert(0, snap.Address.Clone());
                    r = d;
                }
            }
        }
        repo.Save(r);
        snap.RecipientId = r.Id;
        App.Services.NotifyDataChanged("recipients");
        StatusText.Text = $"Címjegyzékbe mentve: {r.DisplayName}";
        return r.Id;
    }

    // ------------------------------------------------------------------ azonosító

    private void NextId_Click(object sender, RoutedEventArgs e)
    {
        var international = _vm.Shipment.Kind is ShipmentKind.InternationalRegistered or ShipmentKind.InternationalReturnReceipt;
        var format = international ? TrackingFormat.UpuS10 : TrackingFormat.Domestic16;
        var next = App.Services.TrackingIds.NextUnused(format);
        if (next == null)
        {
            MessageBox.Show(Window.GetWindow(this), $"Nincs fel nem használt importált {(international ? "nemzetközi (UPU S10)" : "belföldi (16 jegyű)")} azonosító.\n\nAz Azonosítók, ePostakönyv oldalon importálhatja a Postától kapott azonosítókat (szöveg, CSV/XLSX vagy ePostakönyv PDF).",
                "Küldeményazonosító", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (MessageBox.Show(Window.GetWindow(this), $"A következő importált azonosító: {TrackingNumbers.Format(next)}\n\nHozzárendeli ehhez a küldeményhez? Mentéskor felhasználtként jelölődik.",
                "Küldeményazonosító", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            _vm.TrackingNumber = next;
    }

    private void Track_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_vm.TrackingNumber)) return;
        OpenUrl(TrackingNumbers.TrackingUrl(_vm.TrackingNumber));
    }

    public static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException) { MessageBox.Show(ex.Message); }
    }

    public static void OpenFile(string path) => OpenUrl(path);

    // ------------------------------------------------------------------ mentés, PDF, nyomtatás

    private bool ValidateForOutput(string action)
    {
        var errors = ServiceRules.Validate(_vm.Shipment).Where(i => i.Severity == Severity.Error).ToList();
        if (errors.Count == 0) return true;
        var r = MessageBox.Show(Window.GetWindow(this), $"{action} előtt javítandó:\n\n{string.Join("\n", errors.Select(i => "• " + i.Message))}\n\nFolytatja így is?",
            "Ellenőrzés", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        return r == MessageBoxResult.Yes;
    }

    private bool DoSave(bool quiet = false)
    {
        var s = _vm.Shipment;
        if (string.IsNullOrWhiteSpace(s.Recipient.Name))
        {
            if (!quiet) StatusText.Text = "Mentéshez adja meg a címzettet.";
            return false;
        }
        try
        {
            if (s.Status == ShipmentStatus.Draft && !ServiceRules.Validate(s).Any(i => i.Severity == Severity.Error)) s.Status = ShipmentStatus.ReadyToPrint;
            App.Services.Shipments.Save(s);
            if (!string.IsNullOrEmpty(s.TrackingNumber)) App.Services.TrackingIds.MarkUsed(s.TrackingNumber, s.Id);
            if (s.Recipient.RecipientId is long rid) App.Services.Recipients.MarkUsed(rid);
            var settings = App.Services.Settings;
            settings.LastSenderId = s.SenderId;
            App.Services.SaveSettings(settings);
            _vm.IsDirty = false;
            _vm.RefreshHeader();
            App.Services.NotifyDataChanged("shipments");
            StatusText.Text = $"Mentve: {s.InternalId} ({DateTime.Now:HH:mm})";
            return true;
        }
        catch (DuplicateTrackingException ex)
        {
            MessageBox.Show(Window.GetWindow(this), ex.Message, "Ismétlődő azonosító", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e) => DoSave();
    private void New_Click(object sender, RoutedEventArgs e) => ((IPage)this).New();

    bool IPage.New()
    {
        if (HasUnsavedChanges && MessageBox.Show(Window.GetWindow(this), "A jelenlegi küldemény nincs mentve. Új küldeményt kezd?", "Új küldemény",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return true;
        NewShipment();
        return true;
    }

    bool IPage.Save() => DoSave() || true;
    bool IPage.Print() { PrintAll_Click(this, new RoutedEventArgs()); return true; }
    bool IPage.ExportPdf() { Pdf_Click(this, new RoutedEventArgs()); return true; }
    bool IPage.Find() { SearchBox.Focus(); SearchBox.SelectAll(); return true; }

    private void Pdf_Click(object sender, RoutedEventArgs e)
    {
        if (!ValidateForOutput("PDF-export")) return;
        var s = _vm.Shipment;
        var dlg = new PdfExportWindow(s, _envelopeOnly ? new[] { DocumentKind.Envelope } : null) { Owner = Window.GetWindow(this) };
        if (dlg.ShowDialog() == true)
        {
            DoSave(quiet: true);
            StatusText.Text = $"PDF mentve: {dlg.SavedPath}";
        }
    }

    private void PrintAll_Click(object sender, RoutedEventArgs e)
    {
        if (!ValidateForOutput("Nyomtatás")) return;
        if (!DoSave(quiet: true) && !string.IsNullOrWhiteSpace(_vm.Shipment.Recipient.Name)) return;
        var s = _vm.Shipment;
        var kinds = _envelopeOnly ? new List<DocumentKind> { s.EnvelopeOptions.Window ? DocumentKind.WindowInsert : DocumentKind.Envelope } : App.Services.Documents.RequiredKinds(s).ToList();
        var steps = BuildSteps(new[] { s }, kinds);
        var w = new PrintAllWindow(steps) { Owner = Window.GetWindow(this) };
        w.ShowDialog();
        AfterPrint(new[] { s }, w);
        RefreshPreview();
    }

    /// <summary>Nyomtatási lépések: dokumentumtípusonként egy lépés (azonos papír és tálca).</summary>
    public static List<PrintStep> BuildSteps(IReadOnlyList<Shipment> shipments, IReadOnlyList<DocumentKind> kinds)
    {
        var docs = App.Services.Documents;
        var steps = new List<PrintStep>();
        foreach (var kind in kinds)
        {
            // Azonos sablonú dokumentumok egy lépésben (pl. azonos méretű borítékok).
            // Csak azok a küldemények, amelyekhez ez a dokumentum ténylegesen tartozik (vegyes kijelölésnél is).
            var isFormKind = kind is DocumentKind.PostingReceipt or DocumentKind.InternationalReturnReceipt;
            var groups = shipments.Where(s => docs.RequiredKinds(s).Contains(kind) || kinds.Count == 1 && kind is DocumentKind.Envelope or DocumentKind.Label)
                .Select(s => (Shipment: s, Doc: docs.Prepare(s, kind, RenderLayers.PrintWithBackground, backSides: isFormKind)))
                .GroupBy(x => x.Doc.Template.Id);
            foreach (var g in groups)
            {
                var first = g.First().Doc;
                var merged = new RenderedDocument { Template = first.Template };
                foreach (var x in g) merged.Pages.AddRange(x.Doc.Rendered.Pages);
                var profile = docs.ProfileFor(kind);
                var isForm = kind is DocumentKind.PostingReceipt or DocumentKind.InternationalReturnReceipt;
                steps.Add(new PrintStep
                {
                    Title = $"{first.DisplayName} – {g.Count()} db",
                    Document = new PreparedDocument(kind, first.Template, merged),
                    Profile = profile,
                    PrintBackground = isForm && App.Services.Settings.PrintFormsOnBlankPaper && !profile.PrePrinted,
                    ShipmentIds = g.Select(x => x.Shipment.Id).Where(id => id > 0).ToList(),
                });
            }
        }
        return steps;
    }

    public static void AfterPrint(IReadOnlyList<Shipment> shipments, PrintAllWindow w)
    {
        if (!w.AnySent) return;
        var simulated = w.Steps.All(s => s.Outcome != PrintOutcome.Submitted);
        var question = simulated
            ? "A szimulált nyomtatás fájlba írta a dokumentumokat. Megjelöli a küldeményeket nyomtatottként?"
            : "A nyomtatási feladatok a nyomtatási sorba kerültek.\n\nEllenőrizze a kinyomtatott lapokat: rendben kinyomtatódott minden dokumentum?\n\nIgen: „Nyomtatva (megerősítve)”\nNem: „Nyomtatási sorba küldve” marad";
        var res = MessageBox.Show(w.Owner, question, "Nyomtatás eredménye", MessageBoxButton.YesNo, MessageBoxImage.Question);
        var status = res == MessageBoxResult.Yes ? ShipmentStatus.PrintedConfirmed : ShipmentStatus.SentToQueue;
        foreach (var s in shipments.Where(s => s.Id > 0))
        {
            if (s.Status < status || s.Status == ShipmentStatus.ReadyToPrint || s.Status == ShipmentStatus.Draft) s.Status = status;
            try { App.Services.Shipments.Save(s); }
            catch (DuplicateTrackingException ex) { App.Log(ex.Message); }
        }
        App.Services.NotifyDataChanged("shipments");
    }
}
