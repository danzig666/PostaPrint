using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
using PostaPrint.App.Services;
using PostaPrint.App.ViewModels;
using PostaPrint.Core.Model;
using PostaPrint.Data;
using PostaPrint.Integrations;

namespace PostaPrint.App.Views;

public sealed class ShipmentRow(Shipment s)
{
    public Shipment Shipment { get; } = s;
    public string InternalId => Shipment.InternalId;
    public string Created => Shipment.CreatedAt.ToString("yyyy.MM.dd HH:mm", CultureInfo.InvariantCulture);
    public string Recipient => Shipment.Recipient.Name + (Shipment.Recipient.Department.Length > 0 ? " – " + Shipment.Recipient.Department : "");
    public string City => Shipment.Recipient.Address.City;
    public string Kind => ShipmentNames.Display(Shipment.Kind);
    public string Tracking => TrackingNumbers.Format(Shipment.TrackingNumber);
    public string Status => ShipmentNames.Display(Shipment.Status);
    public string Project => Shipment.ProjectName;
}

public sealed class DocRow(ShipmentDocumentRef d)
{
    public string FilePath => d.FilePath;
    public string Display => $"{ShipmentNames.Display(d.Kind)} – {Path.GetFileName(d.FilePath)}{(File.Exists(d.FilePath) ? "" : " (nem található)")}";
}

/// <summary>Küldeménynapló: szűrés, állapotkezelés (piszkozat → … → visszaérkezett), újranyomtatás, másolás, igazolások.</summary>
public partial class RegisterPage : UserControl, IPage
{
    private readonly DispatcherTimer _timer;
    private bool _ready;

    public RegisterPage()
    {
        InitializeComponent();
        var statuses = new List<Choice<ShipmentStatus?>> { new(null, "Minden állapot") };
        statuses.AddRange(Enum.GetValues<ShipmentStatus>().Select(s => new Choice<ShipmentStatus?>(s, ShipmentNames.Display(s))));
        StatusFilter.ItemsSource = statuses; StatusFilter.SelectedIndex = 0;
        var kinds = new List<Choice<ShipmentKind?>> { new(null, "Minden típus") };
        kinds.AddRange(Enum.GetValues<ShipmentKind>().Select(k => new Choice<ShipmentKind?>(k, ShipmentNames.Display(k))));
        KindFilter.ItemsSource = kinds; KindFilter.SelectedIndex = 0;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _timer.Tick += (_, _) => { _timer.Stop(); Reload(); };
        App.Services.DataChanged += (_, w) => { if (w == "shipments" && IsVisible) Dispatcher.BeginInvoke(() => Reload()); };
        _ready = true;
    }

    void IPage.OnShown()
    {
        var senders = new List<Choice<long?>> { new(null, "Minden feladó") };
        senders.AddRange(App.Services.Senders.GetAll().Select(s => new Choice<long?>(s.Id, s.Name)));
        var sel = (SenderFilter.SelectedItem as Choice<long?>)?.Value;
        _ready = false;
        SenderFilter.ItemsSource = senders;
        SenderFilter.SelectedItem = senders.FirstOrDefault(s => s.Value == sel) ?? senders[0];
        ProjectFilter.ItemsSource = App.Services.Shipments.Projects();
        _ready = true;
        EfjButton.Visibility = App.Services.Settings.EfjExportEnabled ? Visibility.Visible : Visibility.Collapsed;
        Reload();
    }

    bool IPage.Find() { SearchBox.Focus(); return true; }

    private void Filter_Changed(object sender, EventArgs e)
    {
        if (!_ready || !IsLoaded) return;
        _timer.Stop();
        _timer.Start();
    }

    private void Reload()
    {
        var q = new ShipmentQuery
        {
            Text = SearchBox.Text,
            Status = (StatusFilter.SelectedItem as Choice<ShipmentStatus?>)?.Value,
            Kind = (KindFilter.SelectedItem as Choice<ShipmentKind?>)?.Value,
            SenderId = (SenderFilter.SelectedItem as Choice<long?>)?.Value,
            Project = ProjectFilter.Text ?? "",
            From = FromDate.SelectedDate,
            To = ToDate.SelectedDate,
            Limit = 5000,
        };
        var rows = App.Services.Shipments.Search(q).Select(s => new ShipmentRow(s)).ToList();
        Grid.ItemsSource = rows;
        CountText.Text = $"{rows.Count} küldemény" + string.Concat(rows.GroupBy(r => r.Shipment.Status).OrderBy(g => g.Key).Select(g => $"   •   {ShipmentNames.Display(g.Key)}: {g.Count()}"));
    }

    private List<Shipment> Selected => Grid.SelectedItems.OfType<ShipmentRow>().Select(r => r.Shipment).ToList();

    private void Grid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var s = Selected.FirstOrDefault();
        if (s == null) { DetailText.Text = ""; DocsList.ItemsSource = null; ProofText.Text = ""; LogText.Text = ""; return; }
        DetailText.Text =
            $"{s.InternalId} – {ShipmentNames.Display(s.Status)}\n" +
            $"Feladó: {s.Sender.Name}\n" +
            $"Címzett: {string.Join(", ", AddressFormatter.RecipientLines(s.Recipient))}\n" +
            $"Típus: {ShipmentNames.Display(s.Kind)} ({ShipmentNames.Display(s.Services)})\n" +
            $"Boríték: {EnvelopeSizes.Resolve(s.EnvelopeCode)?.DisplayName ?? s.EnvelopeCode}{(s.EnvelopeOptions.Window ? ", ablakos" : "")}\n" +
            $"Azonosító: {(s.TrackingNumber.Length > 0 ? TrackingNumbers.Format(s.TrackingNumber) : "–")}\n" +
            (s.FileNumber.Length > 0 ? $"Iktatószám: {s.FileNumber}\n" : "") +
            (s.ProjectName.Length > 0 ? $"Projekt: {s.ProjectName}\n" : "") +
            (s.PostedAt is { } p ? $"Feladva: {p:yyyy.MM.dd}\n" : "") +
            (s.DeliveredAt is { } d ? $"Kézbesítve: {d:yyyy.MM.dd}\n" : "") +
            (s.Note.Length > 0 ? $"Megjegyzés: {s.Note}" : "");
        DocsList.ItemsSource = s.Documents.Select(x => new DocRow(x)).ToList();
        ProofText.Text = string.IsNullOrEmpty(s.ProofOfDeliveryPath) ? "Nincs csatolva." : Path.GetFileName(s.ProofOfDeliveryPath);
        var log = App.Services.Shipments.PrintLog(s.Id);
        LogText.Text = log.Count == 0 ? "Nincs nyomtatás." : string.Join("\n", log.Select(l => $"{l.At:yyyy.MM.dd HH:mm} {l.Document} → {l.Printer}: {l.Outcome}{(l.Message.Length > 0 ? " – " + l.Message.Split('\n')[0] : "")}"));
    }

    private void Grid_MouseDoubleClick(object sender, MouseButtonEventArgs e) => Open_Click(sender, e);

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        if (Selected.FirstOrDefault() is not { } s) return;
        var page = (Window.GetWindow(this) as MainWindow)?.NavigateTo<ShipmentPage>("shipment");
        page?.Open(App.Services.Shipments.Get(s.Id)!);
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        if (Selected.FirstOrDefault() is not { } s) return;
        var page = (Window.GetWindow(this) as MainWindow)?.NavigateTo<ShipmentPage>("shipment");
        page?.Open(s.CopyAsNew());
    }

    private void Reprint_Click(object sender, RoutedEventArgs e)
    {
        var list = Selected;
        if (list.Count == 0) return;
        var kinds = list.SelectMany(s => App.Services.Documents.RequiredKinds(s)).Distinct().ToList();
        var w = new PrintAllWindow(ShipmentPage.BuildSteps(list, kinds)) { Owner = Window.GetWindow(this), Title = "Újranyomtatás" };
        w.ShowDialog();
        ShipmentPage.AfterPrint(list, w);
        Reload();
    }

    private void SetStatus(IEnumerable<Shipment> list, ShipmentStatus status, DateTime? date = null)
    {
        foreach (var s in list)
        {
            s.Status = status;
            if (status == ShipmentStatus.Posted) s.PostedAt = date ?? DateTime.Today;
            if (status == ShipmentStatus.Delivered) s.DeliveredAt = date ?? DateTime.Today;
            App.Services.Shipments.Save(s);
        }
        Reload();
    }

    private void Posted_Click(object sender, RoutedEventArgs e)
    {
        var list = Selected;
        if (list.Count == 0) return;
        var missing = list.Count(s => ServiceRules.IsBooked(s.Kind) && string.IsNullOrEmpty(s.TrackingNumber));
        if (missing > 0 && MessageBox.Show(Window.GetWindow(this), $"{missing} nyilvántartott küldeménynek nincs azonosítója. Feladottként jelöli így is?", "Feladás",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        SetStatus(list, ShipmentStatus.Posted);
    }

    private void Status_Click(object sender, RoutedEventArgs e)
    {
        var list = Selected;
        if (list.Count == 0) return;
        var menu = new ContextMenu();
        foreach (var st in Enum.GetValues<ShipmentStatus>())
        {
            var item = new MenuItem { Header = ShipmentNames.Display(st) };
            item.Click += (_, _) => SetStatus(list, st);
            menu.Items.Add(item);
        }
        menu.PlacementTarget = (UIElement)sender;
        menu.IsOpen = true;
    }

    private void Track_Click(object sender, RoutedEventArgs e)
    {
        foreach (var s in Selected.Where(s => s.TrackingNumber.Length > 0).Take(5))
            ShipmentPage.OpenUrl(TrackingNumbers.TrackingUrl(s.TrackingNumber));
    }

    private List<Shipment> SelectedOrAll => Selected.Count > 0 ? Selected : (Grid.ItemsSource as IEnumerable<ShipmentRow>)?.Select(r => r.Shipment).ToList() ?? new();

    private void PostingList_Click(object sender, RoutedEventArgs e)
    {
        var list = SelectedOrAll;
        if (list.Count == 0) return;
        var dlg = new SaveFileDialog { Filter = "Excel-munkafüzet (*.xlsx)|*.xlsx|CSV (*.csv)|*.csv", FileName = $"feladojegyzek_{DateTime.Today:yyyy-MM-dd}.xlsx" };
        if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
        PostingListExporter.Export(dlg.FileName, list);
        CountText.Text = $"Feladójegyzék mentve ({list.Count} tétel): {dlg.FileName}";
    }

    private void Efj_Click(object sender, RoutedEventArgs e)
    {
        var list = SelectedOrAll;
        var header = App.Services.Settings.EfjHeader;
        var problems = EfjExporter.Validate(header, list);
        if (problems.Count > 0)
        {
            MessageBox.Show(Window.GetWindow(this), "Az EFJ-export nem készíthető el:\n\n" + string.Join("\n", problems.Take(25).Select(p => "• " + (p.InternalId.Length > 0 ? p.InternalId + ": " : "") + p.Message)) +
                "\n\nA fejlécadatokat (vevőkód, megállapodás, tértivevény-mód) a Beállítások oldalon adhatja meg.", "EFJ-export", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var dlg = new SaveFileDialog { Filter = "EFJ XML (*.xml)|*.xml", FileName = $"efj_{DateTime.Now:yyyyMMdd_HHmm}.xml" };
        if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
        EfjExporter.Export(dlg.FileName, header, list);
        MessageBox.Show(Window.GetWindow(this), $"EFJ XML mentve ({list.Count} tétel).\n\nKÍSÉRLETI funkció: beküldés előtt az ePostakönyvben ellenőrizze, és a Posta jóváhagyása szükséges.", "EFJ-export");
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        var list = Selected;
        if (list.Count == 0) return;
        if (MessageBox.Show(Window.GetWindow(this), $"{list.Count} küldemény végleges törlése a naplóból? (A mentett PDF-ek megmaradnak.)", "Törlés",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        foreach (var s in list)
        {
            App.Services.Shipments.Delete(s.Id);
            if (s.TrackingNumber.Length > 0) App.Services.TrackingIds.MarkUnused(s.TrackingNumber);
        }
        Reload();
    }

    private void Doc_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as System.Windows.Documents.Hyperlink)?.Tag is string path && File.Exists(path)) ShipmentPage.OpenFile(path);
    }

    private void AttachProof_Click(object sender, RoutedEventArgs e)
    {
        if (Selected.FirstOrDefault() is not { } s) return;
        var dlg = new OpenFileDialog { Filter = "PDF (*.pdf)|*.pdf|Minden fájl|*.*" };
        if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
        s.ProofOfDeliveryPath = CopyProof(dlg.FileName, s);
        if (s.Status < ShipmentStatus.Delivered) { s.Status = ShipmentStatus.Delivered; s.DeliveredAt ??= DateTime.Today; }
        App.Services.Shipments.Save(s);
        Reload();
    }

    /// <summary>Az igazolás az adatkönyvtárba másolódik (a mentés része lesz).</summary>
    public static string CopyProof(string source, Shipment s)
    {
        var dir = Path.Combine(App.Services.Paths.ProofsDirectory, s.CreatedAt.Year.ToString(CultureInfo.InvariantCulture));
        Directory.CreateDirectory(dir);
        var name = $"{s.InternalId}_{PostaPrint.Core.Text.TextNormalizer.FileSafe(Path.GetFileNameWithoutExtension(source), 60)}{Path.GetExtension(source)}";
        var target = PostaPrint.Core.Text.FileNameTemplate.MakeUnique(dir, name);
        File.Copy(source, target);
        return target;
    }

    private void OpenProof_Click(object sender, RoutedEventArgs e)
    {
        if (Selected.FirstOrDefault() is { ProofOfDeliveryPath.Length: > 0 } s && File.Exists(s.ProofOfDeliveryPath)) ShipmentPage.OpenFile(s.ProofOfDeliveryPath);
    }
}
