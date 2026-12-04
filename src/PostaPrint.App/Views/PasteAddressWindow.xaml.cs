using System.Windows;
using PostaPrint.Core.Model;

namespace PostaPrint.App.Views;

/// <summary>Beillesztett cím felismerése; a felhasználó a mezőket mentés előtt ellenőrzi.</summary>
public partial class PasteAddressWindow : Window
{
    public ParsedAddress? Result { get; private set; }
    private ParsedAddress? _parsed;

    public PasteAddressWindow(string initial)
    {
        InitializeComponent();
        Input.Text = initial;
        Loaded += (_, _) => Input.Focus();
    }

    private void Input_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        _parsed = AddressParser.Parse(Input.Text);
        var p = _parsed;
        NameBox.Text = p.Name; DeptBox.Text = p.Department; ContactBox.Text = p.ContactName;
        ZipBox.Text = p.Address.PostalCode; CityBox.Text = p.Address.City;
        StreetBox.Text = p.Address.StreetName; TypeBox.Text = p.Address.StreetType; HouseBox.Text = p.Address.HouseNumber;
        BuildingBox.Text = p.Address.BuildingDetail; PoBoxBox.Text = p.Address.PoBox; CountryBox.Text = p.Address.Country;
        var notes = p.Notes.ToList();
        // Hiányzó település pótlása az irányítószámból (a Posta jegyzéke alapján).
        if (CityBox.Text.Trim().Length == 0 && ZipBox.Text.Trim().Length == 4 && PostaPrint.App.ViewModels.ShipmentViewModel.Lookup() is { IsLoaded: true } lk)
        {
            var cities = lk.CitiesFor(ZipBox.Text.Trim());
            if (cities.Count == 1) { CityBox.Text = cities[0]; notes.Add($"Település az irányítószámból: {cities[0]}"); }
        }
        if (p.Unassigned.Count > 0) notes.Add("Fel nem dolgozott sorok: " + string.Join(" | ", p.Unassigned));
        notes.Insert(0, $"Felismerés biztonsága: {p.Confidence:P0}");
        NotesText.Text = string.Join("\n", notes);
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        var r = new ParsedAddress
        {
            Name = NameBox.Text.Trim(), Department = DeptBox.Text.Trim(), ContactName = ContactBox.Text.Trim(),
            Email = _parsed?.Email ?? "", Phone = _parsed?.Phone ?? "",
            Address = new PostalAddress
            {
                PostalCode = ZipBox.Text.Trim(), City = CityBox.Text.Trim(), StreetName = StreetBox.Text.Trim(), StreetType = TypeBox.Text.Trim(),
                HouseNumber = HouseBox.Text.Trim(), BuildingDetail = BuildingBox.Text.Trim(), PoBox = PoBoxBox.Text.Trim(), Country = CountryBox.Text.Trim(),
            },
        };
        if (r.Name.Length == 0)
        {
            MessageBox.Show(this, "Adja meg a címzett nevét.", Title, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        Result = r;
        DialogResult = true;
    }
}
