using System.Windows.Controls;
using PostaPrint.Core.Model;

namespace PostaPrint.App.Controls;

/// <summary>Postai cím szerkesztése (DataContext: <see cref="PostalAddress"/>).</summary>
public partial class AddressEditor : UserControl
{
    public AddressEditor()
    {
        InitializeComponent();
        TypeBox.ItemsSource = StreetTypes.Common;
    }
}
