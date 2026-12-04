using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
using PostaPrint.App.ViewModels;
using PostaPrint.Core.Model;
using PostaPrint.Data;
using PostaPrint.Integrations;

namespace PostaPrint.App.Views;

public sealed class RecipientRow(Recipient r)
{
    public Recipient Recipient { get; } = r;
    public string Star => Recipient.IsFavorite ? "★" : "";
    public string Name => Recipient.Name;
    public string Department => Recipient.Department;
    public string PostalCode => Recipient.PrimaryAddress.PostalCode;
    public string City => Recipient.PrimaryAddress.City;
    public string Street => AddressFormatter.DisplayStreet(Recipient.PrimaryAddress);
    public string Category => RecipientCategoryNames.Display(Recipient.Category);
}

public sealed class AddressItem(PostalAddress a)
{
    public PostalAddress Address { get; } = a;
    public string Display => (Address.Label.Length > 0 ? Address.Label + ": " : "") + (Address.IsEmpty ? "(üres cím)" : Address.OneLine());
}

/// <summary>Címjegyzék: keresés (ékezetfüggetlen), kategóriák, kedvencek, több cím, import/export, ismétlődések.</summary>
public partial class AddressBookPage : UserControl, IPage
{
    private readonly DispatcherTimer _filterTimer;
    private Recipient? _editing;
    private PostalAddress? _address;

    public AddressBookPage()
    {
        InitializeComponent();
        var cats = Enum.GetValues<RecipientCategory>().Select(c => new Choice<RecipientCategory>(c, RecipientCategoryNames.Display(c))).ToList();
        CategoryBox.ItemsSource = cats;
        var filters = new List<Choice<RecipientCategory?>> { new(null, "Minden kategória") };
        filters.AddRange(cats.Select(c => new Choice<RecipientCategory?>(c.Value, c.Text)));
        CategoryFilter.ItemsSource = filters;
        CategoryFilter.SelectedIndex = 0;
        _filterTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        _filterTimer.Tick += (_, _) => { _filterTimer.Stop(); Reload(); };
        App.Services.DataChanged += (_, what) => { if (what == "recipients") Dispatcher.BeginInvoke(() => Reload(_editing?.Id)); };
        Reload();
    }

    void IPage.OnShown() => Reload(_editing?.Id);
    bool IPage.Find() { SearchBox.Focus(); SearchBox.SelectAll(); return true; }
    bool IPage.Save() { Save_Click(this, new RoutedEventArgs()); return true; }
    bool IPage.New() { New_Click(this, new RoutedEventArgs()); return true; }

    private void Filter_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        _filterTimer.Stop();
        _filterTimer.Start();
    }

    private void Reload(long? select = null)
    {
        var q = new RecipientQuery
        {
            Text = SearchBox.Text,
            Category = (CategoryFilter.SelectedItem as Choice<RecipientCategory?>)?.Value,
            FavoritesOnly = FavoritesOnly.IsChecked == true,
            RecentFirst = RecentFirst.IsChecked == true,
            Limit = 5000,
        };
        var rows = App.Services.Recipients.Search(q).Select(r => new RecipientRow(r)).ToList();
        Grid.ItemsSource = rows;
        var total = App.Services.Recipients.Count();
        CountText.Text = $"{rows.Count} találat / összesen {total} címzett" + (rows.Count >= q.Limit ? " – szűkítse a keresést" : "");
        if (select != null)
        {
            var row = rows.FirstOrDefault(r => r.Recipient.Id == select);
            if (row != null) { Grid.SelectedItem = row; Grid.ScrollIntoView(row); }
        }
    }

    private void Grid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Grid.SelectedItem is RecipientRow row) Edit(App.Services.Recipients.Get(row.Recipient.Id));
    }

    private void Edit(Recipient? r)
    {
        CommitAddress();
        _editing = r;
        Editor.DataContext = r;
        Editor.IsEnabled = r != null;
        EditorStatus.Text = "";
        if (r == null) { AddressList.ItemsSource = null; return; }
        if (r.Addresses.Count == 0) r.Addresses.Add(new PostalAddress());
        RefreshAddresses(0);
    }

    private void RefreshAddresses(int select)
    {
        if (_editing == null) return;
        AddressList.ItemsSource = _editing.Addresses.Select(a => new AddressItem(a)).ToList();
        AddressList.SelectedIndex = Math.Clamp(select, 0, _editing.Addresses.Count - 1);
    }

    private void AddressList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        CommitAddress();
        _address = (AddressList.SelectedItem as AddressItem)?.Address;
        AddressEditor.DataContext = _address;
        AddressLabel.Text = _address?.Label ?? "";
        AddressIssues.Text = _address == null ? "" : string.Join("\n", AddressValidator.Validate(_address).Select(i => i.ToString()));
    }

    private void CommitAddress()
    {
        if (Keyboard.FocusedElement is TextBox tb) tb.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        if (_address != null) _address.Label = AddressLabel.Text.Trim();
    }

    private void AddAddress_Click(object sender, RoutedEventArgs e)
    {
        if (_editing == null) return;
        CommitAddress();
        _editing.Addresses.Add(new PostalAddress());
        RefreshAddresses(_editing.Addresses.Count - 1);
    }

    private void RemoveAddress_Click(object sender, RoutedEventArgs e)
    {
        if (_editing == null || _address == null || _editing.Addresses.Count <= 1) return;
        _editing.Addresses.Remove(_address);
        _address = null;
        RefreshAddresses(0);
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (_editing == null) return;
        CommitAddress();
        if (string.IsNullOrWhiteSpace(_editing.Name)) { EditorStatus.Text = "A név nem lehet üres."; return; }
        _editing.Addresses.RemoveAll(a => a.IsEmpty && _editing.Addresses.Count > 1);
        if (_editing.Id == 0)
        {
            var dups = App.Services.Recipients.FindDuplicates(_editing);
            if (dups.Count > 0 && MessageBox.Show(Window.GetWindow(this), $"Hasonló címzett már létezik:\n{string.Join("\n", dups.Take(5).Select(d => "• " + d.DisplayName + ", " + d.PrimaryAddress.OneLine()))}\n\nMenti így is új bejegyzésként?",
                    "Lehetséges ismétlődés", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
        }
        var id = App.Services.Recipients.Save(_editing);
        EditorStatus.Text = $"Mentve ({DateTime.Now:HH:mm}).";
        Reload(id);
    }

    private void New_Click(object sender, RoutedEventArgs e)
    {
        Grid.SelectedItem = null;
        var r = new Recipient { Name = "" };
        r.Addresses.Add(new PostalAddress());
        Edit(r);
    }

    private void Paste_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new PasteAddressWindow(Clipboard.ContainsText() ? Clipboard.GetText() : "") { Owner = Window.GetWindow(this) };
        if (dlg.ShowDialog() != true || dlg.Result is not { } p) return;
        Grid.SelectedItem = null;
        var r = new Recipient { Name = p.Name, Department = p.Department, ContactName = p.ContactName, Email = p.Email, Phone = p.Phone };
        r.Addresses.Add(p.Address);
        Edit(r);
        EditorStatus.Text = "Ellenőrizze az adatokat, majd mentse.";
    }

    private void Import_Click(object sender, RoutedEventArgs e)
    {
        var w = new ImportWindow(saveToAddressBook: true) { Owner = Window.GetWindow(this) };
        if (w.ShowDialog() == true) Reload();
    }

    private void Export_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SaveFileDialog { Filter = "Excel-munkafüzet (*.xlsx)|*.xlsx|CSV pontosvesszővel (*.csv)|*.csv", FileName = $"cimjegyzek_{DateTime.Today:yyyy-MM-dd}.xlsx" };
        if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
        var rows = (Grid.ItemsSource as IEnumerable<RecipientRow>)?.Select(r => App.Services.Recipients.Get(r.Recipient.Id)!).Where(r => r != null).ToList() ?? new();
        try
        {
            RecipientImporter.Export(dlg.FileName, rows);
            CountText.Text = $"{rows.Count} címzett exportálva: {dlg.FileName}";
        }
        catch (IOException ex) { MessageBox.Show(ex.Message); }
    }

    private void Duplicates_Click(object sender, RoutedEventArgs e)
    {
        var all = App.Services.Recipients.GetAll();
        var groups = DuplicateDetector.Groups(all, DuplicateDetector.KeyOf);
        if (groups.Count == 0) { MessageBox.Show(Window.GetWindow(this), "Nem található ismétlődő címzett.", "Ismétlődések"); return; }
        var text = string.Join("\n\n", groups.Take(30).Select(g => string.Join("\n", g.Select(r => $"• [{r.Id}] {r.DisplayName}, {r.PrimaryAddress.OneLine()} (használat: {r.UseCount})"))));
        var res = MessageBox.Show(Window.GetWindow(this), $"{groups.Count} ismétlődő csoport:\n\n{text}\n\nÖsszevonja őket? Csoportonként a leggyakrabban használt bejegyzés marad; a többi címei hozzá kerülnek, majd a többi törlődik.",
            "Ismétlődések", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (res != MessageBoxResult.Yes) return;
        foreach (var g in groups)
        {
            var keep = g.OrderByDescending(r => r.UseCount).ThenBy(r => r.Id).First();
            foreach (var other in g.Where(r => r.Id != keep.Id))
            {
                foreach (var a in other.Addresses.Where(a => !keep.Addresses.Any(k => DuplicateDetector.SameAddress(k, a)))) keep.Addresses.Add(a);
                keep.IsFavorite |= other.IsFavorite;
                keep.UseCount += other.UseCount;
                App.Services.Recipients.Delete(other.Id);
            }
            App.Services.Recipients.Save(keep);
        }
        Reload();
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        var selected = Grid.SelectedItems.OfType<RecipientRow>().ToList();
        if (selected.Count == 0) return;
        if (MessageBox.Show(Window.GetWindow(this), $"{selected.Count} címzett törlése? A korábbi küldemények adatai (pillanatkép) megmaradnak.", "Törlés",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        foreach (var r in selected) App.Services.Recipients.Delete(r.Recipient.Id);
        Edit(null);
        Reload();
    }

    private void Grid_MouseDoubleClick(object sender, MouseButtonEventArgs e) => NewShipment_Click(sender, e);

    private void NewShipment_Click(object sender, RoutedEventArgs e)
    {
        if (_editing == null || _editing.Id == 0) return;
        CommitAddress();
        var page = (Window.GetWindow(this) as MainWindow)?.NavigateTo<ShipmentPage>("shipment");
        page?.UseRecipient(_editing, _address);
    }
}
