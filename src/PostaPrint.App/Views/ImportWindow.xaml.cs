using System.Windows;
using System.Windows.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Win32;
using PostaPrint.App.ViewModels;
using PostaPrint.Core.Model;
using PostaPrint.Data;
using PostaPrint.Integrations;

namespace PostaPrint.App.Views;

public sealed class MappingColumn : ObservableObject
{
    public required int Index { get; init; }
    public required string Header { get; init; }
    public string Sample { get; init; } = "";
    public required IReadOnlyList<Choice<ImportField>> Options { get; init; }
    private ImportField _field;
    public ImportField Field { get => _field; set => SetProperty(ref _field, value); }
}

public sealed class ImportRowView(ImportRow row) : ObservableObject
{
    public ImportRow Row { get; } = row;
    public int RowNumber => Row.RowNumber;
    public string Name => Row.Recipient.DisplayName;
    public string PostalCode => Row.Recipient.PrimaryAddress.PostalCode;
    public string City => Row.Recipient.PrimaryAddress.City;
    public string Street => AddressFormatter.DisplayStreet(Row.Recipient.PrimaryAddress);
    public string DuplicateText => (Row.IsDuplicateInFile ? "fájlban " : "") + (Row.IsDuplicateInAddressBook ? "címjegyzékben" : "");
    public string IssuesText => string.Join("; ", Row.Issues.Select(i => i.Message));
    public bool Include { get => Row.Include; set { Row.Include = value; OnPropertyChanged(); } }
}

/// <summary>
/// Importvarázsló: fájl → oszlop-hozzárendelés → előnézet hibákkal és ismétlődésekkel → sorok kizárása.
/// Címjegyzék-import módban menti a címzetteket; tömeges módban a sorokat adja vissza.
/// </summary>
public partial class ImportWindow : Window
{
    private readonly bool _saveToAddressBook;
    private TabularData? _data;
    private string _path = "";
    private List<MappingColumn> _mapping = new();
    private List<ImportRowView> _rows = new();
    private bool _updating;

    public IReadOnlyList<ImportRow> Result { get; private set; } = Array.Empty<ImportRow>();
    public string SourceName => Path.GetFileName(_path);

    public ImportWindow(bool saveToAddressBook, string? path = null)
    {
        InitializeComponent();
        _saveToAddressBook = saveToAddressBook;
        Title = saveToAddressBook ? "Címzettek importálása a címjegyzékbe" : "Címlista betöltése tömeges levelezéshez";
        OkButton.Content = saveToAddressBook ? "Importálás a címjegyzékbe" : "Átvétel";
        SkipDupCheck.Visibility = saveToAddressBook ? Visibility.Visible : Visibility.Collapsed;
        CategoryBox.ItemsSource = Enum.GetValues<RecipientCategory>().Select(c => new Choice<RecipientCategory>(c, RecipientCategoryNames.Display(c))).ToList();
        CategoryBox.SelectedValue = RecipientCategory.Egyeb;
        ProfileBox.ItemsSource = App.Services.ImportProfiles.All().Select(p => p.Value).ToList();
        if (path != null) Loaded += (_, _) => Load(path);
    }

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = "Táblázatok és névjegyek (*.csv;*.txt;*.xlsx;*.vcf)|*.csv;*.txt;*.tsv;*.xlsx;*.xlsm;*.vcf|Minden fájl|*.*" };
        if (dlg.ShowDialog(this) == true) Load(dlg.FileName);
    }

    private void Load(string path)
    {
        _path = path;
        try
        {
            if (Path.GetExtension(path).Equals(".vcf", StringComparison.OrdinalIgnoreCase))
            {
                var list = VCardReader.Read(path);
                _data = null;
                SheetBox.ItemsSource = null;
                MappingList.ItemsSource = null;
                SetRows(list.Select((r, i) => new ImportRow { RowNumber = i + 1, Recipient = r }).ToList());
                SourceText.Text = $"{Path.GetFileName(path)} – {list.Count} névjegy";
                return;
            }
            _updating = true;
            if (Path.GetExtension(path).StartsWith(".xls", StringComparison.OrdinalIgnoreCase))
            {
                SheetBox.ItemsSource = XlsxIo.SheetNames(path);
                SheetBox.SelectedIndex = 0;
            }
            else SheetBox.ItemsSource = null;
            _updating = false;
            ReadTable();
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or NotSupportedException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            _updating = false;
            MessageBox.Show(this, $"A fájl nem olvasható:\n{ex.Message}", Title, MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ReadTable()
    {
        _data = XlsxIo.ReadAny(_path, SheetBox.SelectedItem as string, HeaderCheck.IsChecked == true);
        SourceText.Text = $"{_data.SourceDescription} – {_data.Rows.Count} sor, {_data.Headers.Count} oszlop";
        var options = Enum.GetValues<ImportField>().Select(f => new Choice<ImportField>(f, ImportFieldNames.Display(f))).ToList();
        var map = RecipientImporter.AutoMap(_data, ProfileBox.SelectedItem as ImportProfile);
        _mapping = _data.Headers.Select((h, i) => new MappingColumn
        {
            Index = i, Header = h, Options = options, Field = map[i],
            Sample = string.Join(" | ", _data.Rows.Take(3).Select(r => i < r.Length ? r[i] : "")),
        }).ToList();
        MappingList.ItemsSource = _mapping;
        Convert();
    }

    private void Convert()
    {
        if (_data == null) return;
        var map = _mapping.ToDictionary(m => m.Index, m => m.Field);
        var rows = RecipientImporter.Convert(_data, map, CategoryBox.SelectedValue is RecipientCategory c ? c : RecipientCategory.Egyeb);
        SetRows(rows);
    }

    private void SetRows(List<ImportRow> rows)
    {
        // Hiányzó település pótlása az irányítószámból (belföldi címeknél, ha egyértelmű).
        if (PostaPrint.App.ViewModels.ShipmentViewModel.Lookup() is { IsLoaded: true } lookup)
        {
            foreach (var r in rows)
            {
                var a = r.Recipient.PrimaryAddress;
                if (!a.IsDomestic || a.City.Trim().Length > 0 || a.PostalCode.Length != 4) continue;
                var cities = lookup.CitiesFor(a.PostalCode);
                if (cities.Count != 1) continue;
                a.City = cities[0];
                r.Issues.RemoveAll(i => i.Message.Contains("település", StringComparison.OrdinalIgnoreCase));
                r.Issues.Add(new ValidationIssue(Severity.Info, $"Település az irányítószámból kitöltve: {cities[0]}"));
            }
        }
        RecipientImporter.MarkDuplicates(rows);
        // Összevetés a címjegyzékkel (név + cím alapján).
        var book = App.Services.Recipients.GetAll();
        var keys = book.GroupBy(DuplicateDetector.KeyOf).ToDictionary(g => g.Key, g => g.First().Id);
        foreach (var r in rows)
        {
            if (keys.TryGetValue(DuplicateDetector.KeyOf(r.Recipient), out var id))
            {
                r.IsDuplicateInAddressBook = true;
                r.ExistingRecipientId = id;
            }
            if (r.IsDuplicateInFile) r.Include = false;
        }
        _rows = rows.Select(r => new ImportRowView(r)).ToList();
        RowsGrid.ItemsSource = _rows;
        UpdateSummary();
    }

    private void UpdateSummary()
    {
        var errors = _rows.Count(r => r.Row.HasErrors);
        var dupFile = _rows.Count(r => r.Row.IsDuplicateInFile);
        var dupBook = _rows.Count(r => r.Row.IsDuplicateInAddressBook);
        SummaryText.Text = $"{_rows.Count} sor, ebből hibás: {errors}, fájlon belül ismétlődő: {dupFile}, címjegyzékben már szerepel: {dupBook}. Importálásra kijelölve: {_rows.Count(r => r.Include)}.";
    }

    private void Map_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (!_updating && IsLoaded) Convert();
    }

    private void SheetBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_updating && _path.Length > 0) ReadTable();
    }

    private void Reload_Click(object sender, RoutedEventArgs e)
    {
        if (_path.Length > 0 && _data != null) ReadTable();
    }

    private void ProfileBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ProfileBox.SelectedItem is not ImportProfile p) return;
        HeaderCheck.IsChecked = p.HasHeader;
        CategoryBox.SelectedValue = p.DefaultCategory;
        if (_path.Length > 0 && _data != null) ReadTable();
    }

    private void SaveProfile_Click(object sender, RoutedEventArgs e)
    {
        if (_data == null) return;
        var name = InputBox.Ask(this, "Importprofil neve:", "Importprofil", (ProfileBox.SelectedItem as ImportProfile)?.Name ?? Path.GetFileNameWithoutExtension(_path));
        if (string.IsNullOrWhiteSpace(name)) return;
        var p = new ImportProfile
        {
            Name = name.Trim(),
            HasHeader = HeaderCheck.IsChecked == true,
            SheetName = SheetBox.SelectedItem as string ?? "",
            DefaultCategory = CategoryBox.SelectedValue is RecipientCategory c ? c : RecipientCategory.Egyeb,
        };
        foreach (var m in _mapping) p.Mapping[m.Header] = m.Field;
        App.Services.ImportProfiles.Save(p.Name, p);
        ProfileBox.ItemsSource = App.Services.ImportProfiles.All().Select(x => x.Value).ToList();
    }

    private void ExcludeErrors_Click(object sender, RoutedEventArgs e)
    {
        foreach (var r in _rows.Where(r => r.Row.HasErrors)) r.Include = false;
        UpdateSummary();
    }

    private void ExcludeDups_Click(object sender, RoutedEventArgs e)
    {
        foreach (var r in _rows.Where(r => r.Row.IsDuplicateInFile || r.Row.IsDuplicateInAddressBook && _saveToAddressBook)) r.Include = false;
        UpdateSummary();
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        var selected = _rows.Where(r => r.Include).Select(r => r.Row).ToList();
        if (selected.Count == 0) { MessageBox.Show(this, "Nincs importálásra kijelölt sor."); return; }
        if (selected.Any(r => r.HasErrors) &&
            MessageBox.Show(this, $"{selected.Count(r => r.HasErrors)} kijelölt sor hibás. Ezeket is átveszi?", Title, MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;
        if (_saveToAddressBook)
        {
            var toSave = selected.Where(r => !(SkipDupCheck.IsChecked == true && r.IsDuplicateInAddressBook)).Select(r => r.Recipient).ToList();
            App.Services.Recipients.SaveMany(toSave);
            App.Services.NotifyDataChanged("recipients");
            MessageBox.Show(this, $"{toSave.Count} címzett importálva ({selected.Count - toSave.Count} már szerepelt, kihagyva).", Title);
        }
        Result = selected;
        DialogResult = true;
    }
}

/// <summary>Egyszerű szövegbekérő ablak.</summary>
public static class InputBox
{
    public static string? Ask(Window owner, string prompt, string title, string initial = "")
    {
        var tb = new TextBox { Text = initial, Margin = new Thickness(0, 6, 0, 10), MinWidth = 320 };
        var ok = new Button { Content = "OK", IsDefault = true, Style = (Style)Application.Current.Resources["Primary"] };
        var cancel = new Button { Content = "Mégse", IsCancel = true };
        var w = new Window
        {
            Title = title, Owner = owner, SizeToContent = SizeToContent.WidthAndHeight, ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new StackPanel
            {
                Margin = new Thickness(16),
                Children = { new TextBlock { Text = prompt }, tb, new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { ok, cancel } } },
            },
        };
        ok.Click += (_, _) => w.DialogResult = true;
        w.Loaded += (_, _) => { tb.Focus(); tb.SelectAll(); };
        return w.ShowDialog() == true ? tb.Text : null;
    }
}
