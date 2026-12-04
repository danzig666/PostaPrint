using System.Windows;
using System.Windows.Controls;
using PostaPrint.App.ViewModels;
using PostaPrint.Core.Model;

namespace PostaPrint.App.Controls;

/// <summary>Postai cím szerkesztése (DataContext: <see cref="PostalAddress"/>); irányítószámból a település kitöltése.</summary>
public partial class AddressEditor : UserControl
{
    private string _autoCity = "";

    public AddressEditor()
    {
        InitializeComponent();
        TypeBox.ItemsSource = StreetTypes.Common;
        DataContextChanged += (_, _) => { _autoCity = ""; UpdateFromCode(fill: false); };
    }

    private void ZipBox_TextChanged(object sender, TextChangedEventArgs e) => UpdateFromCode(fill: true);

    private void UpdateFromCode(bool fill)
    {
        var lookup = ShipmentViewModel.Lookup();
        var code = ZipBox.Text.Trim();
        if (lookup is not { IsLoaded: true } || DataContext is not PostalAddress a || !a.IsDomestic || code.Length != 4 || !code.All(char.IsAsciiDigit))
        {
            CityBox.ItemsSource = null;
            HintText.Visibility = Visibility.Collapsed;
            return;
        }
        var cities = lookup.CitiesFor(code);
        CityBox.ItemsSource = cities;
        HintText.Text = cities.Count switch
        {
            0 => "Ismeretlen irányítószám (a Posta jegyzéke szerint).",
            1 => cities[0],
            _ => "Több település: " + string.Join(", ", cities.Take(6)) + " – válasszon a listából.",
        };
        HintText.Visibility = Visibility.Visible;
        // Csak üres vagy általunk kitöltött mezőt írunk felül.
        if (fill && cities.Count == 1 && (CityBox.Text.Trim().Length == 0 || CityBox.Text == _autoCity))
        {
            CityBox.Text = cities[0];
            _autoCity = cities[0];
        }
    }
}
