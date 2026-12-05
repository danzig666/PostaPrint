using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PostaPrint.Data;

namespace PostaPrint.App.Controls;

/// <summary>
/// Közterületnév-mező javaslatlistával: a megadott település (és irányítószám) utcái közül kínál, gépelés
/// közben szűkítve (ékezetfüggetlenül). Választáskor a nevet, a jelleget és – ha még üres és egyértelmű – az
/// irányítószámot is kitölti. Bármi szabadon beírható; a lista csak segítség.
/// </summary>
public partial class StreetBox : UserControl
{
    /// <summary>Az utcanév-tár (tesztekben cserélhető).</summary>
    public static Func<StreetLookup?> Source { get; set; } = () => App.IsInitialized ? App.Services.Streets : null;

    public const int MaxItems = 150;

    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(nameof(Text), typeof(string), typeof(StreetBox),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));
    public static readonly DependencyProperty StreetTypeProperty = DependencyProperty.Register(nameof(StreetType), typeof(string), typeof(StreetBox),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));
    public static readonly DependencyProperty PostalCodeProperty = DependencyProperty.Register(nameof(PostalCode), typeof(string), typeof(StreetBox),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));
    public static readonly DependencyProperty CityProperty = DependencyProperty.Register(nameof(City), typeof(string), typeof(StreetBox),
        new FrameworkPropertyMetadata(""));

    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public string StreetType { get => (string)GetValue(StreetTypeProperty); set => SetValue(StreetTypeProperty, value); }
    public string PostalCode { get => (string)GetValue(PostalCodeProperty); set => SetValue(PostalCodeProperty, value); }
    public string City { get => (string)GetValue(CityProperty); set => SetValue(CityProperty, value); }

    private bool _choosing;
    private IReadOnlyList<StreetEntry> _streets = Array.Empty<StreetEntry>();

    public StreetBox()
    {
        InitializeComponent();
        // A listaelemek ne vegyék el a fókuszt a szövegmezőtől (a téma stílusára építve, betöltéskor).
        Loaded += (_, _) =>
        {
            if (List.ItemContainerStyle != null) return;
            var style = new Style(typeof(ListBoxItem), TryFindResource(typeof(ListBoxItem)) as Style);
            style.Setters.Add(new Setter(FocusableProperty, false));
            style.Setters.Add(new Setter(PaddingProperty, new Thickness(10, 4, 10, 4)));
            style.Setters.Add(new Setter(MinHeightProperty, 30.0));
            List.ItemContainerStyle = style;
        };
    }

    /// <summary>A javaslatok (tesztekhez is): a település utcái a beírt szövegre szűrve.</summary>
    public IReadOnlyList<StreetEntry> Suggestions(bool all = false)
    {
        _streets = Source()?.StreetsFor(PostalCode, City) ?? Array.Empty<StreetEntry>();
        return StreetLookup.Filter(_streets, all ? "" : Edit.Text, MaxItems);
    }

    public bool IsDropDownOpen => DropPopup.IsOpen;

    /// <summary>A lista megnyitása (gépeléskor, ↓ vagy a nyíl gomb). Üres találatnál zárva marad.</summary>
    public void OpenDropDown(bool all = false)
    {
        var items = Suggestions(all);
        List.ItemsSource = items;
        if (items.Count == 0 || (items.Count == 1 && !all && Same(items[0], Edit.Text)))
        {
            DropPopup.IsOpen = false;
            return;
        }
        var total = all ? _streets.Count : StreetLookup.Filter(_streets, Edit.Text, int.MaxValue).Count;
        Footer.Text = total > items.Count ? $"{items.Count} / {total} közterület – gépeljen tovább a szűkítéshez" : $"{total} közterület";
        List.SelectedIndex = -1;
        DropPopup.IsOpen = true;
    }

    private static bool Same(StreetEntry e, string? typed) =>
        string.Equals(PostaPrint.Core.Text.TextNormalizer.SearchKey(e.Name), PostaPrint.Core.Text.TextNormalizer.SearchKey(typed), StringComparison.Ordinal) ||
        string.Equals(PostaPrint.Core.Text.TextNormalizer.SearchKey(e.Display), PostaPrint.Core.Text.TextNormalizer.SearchKey(typed), StringComparison.Ordinal);

    /// <summary>A javaslat átvétele: név, jelleg, és egyértelmű esetben a még üres irányítószám.</summary>
    public void Choose(StreetEntry e)
    {
        _choosing = true;
        try
        {
            Text = e.Name;
            if (e.Type.Length > 0) StreetType = e.Type;
            var code = (PostalCode ?? "").Trim();
            if (e.Codes.Count == 1 && (code.Length != 4 || !code.All(char.IsAsciiDigit))) PostalCode = e.Codes[0];
            DropPopup.IsOpen = false;
            Edit.CaretIndex = Edit.Text.Length;
        }
        finally { _choosing = false; }
    }

    private void Edit_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_choosing || !Edit.IsKeyboardFocusWithin) return;
        OpenDropDown();
    }

    private void Edit_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var open = DropPopup.IsOpen && List.Items.Count > 0;
        switch (e.Key)
        {
            case Key.Down when !open:
            case Key.F4:
            case Key.System when e.SystemKey == Key.Down:
                OpenDropDown(all: Text.Trim().Length == 0);
                e.Handled = DropPopup.IsOpen;
                break;
            case Key.Down:
                List.SelectedIndex = Math.Min(List.Items.Count - 1, List.SelectedIndex + 1);
                List.ScrollIntoView(List.SelectedItem);
                e.Handled = true;
                break;
            case Key.Up when open:
                List.SelectedIndex = Math.Max(0, List.SelectedIndex - 1);
                List.ScrollIntoView(List.SelectedItem);
                e.Handled = true;
                break;
            case Key.PageDown when open:
                List.SelectedIndex = Math.Min(List.Items.Count - 1, List.SelectedIndex + 8);
                List.ScrollIntoView(List.SelectedItem);
                e.Handled = true;
                break;
            case Key.PageUp when open:
                List.SelectedIndex = Math.Max(0, List.SelectedIndex - 8);
                List.ScrollIntoView(List.SelectedItem);
                e.Handled = true;
                break;
            case Key.Enter when open && List.SelectedItem is StreetEntry s:
                Choose(s);
                e.Handled = true;
                break;
            case Key.Tab when open && List.SelectedItem is StreetEntry t:
                Choose(t); // a fókusz továbblép
                break;
            case Key.Escape when DropPopup.IsOpen:
                DropPopup.IsOpen = false;
                e.Handled = true;
                break;
        }
    }

    private void List_PreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if ((e.OriginalSource as DependencyObject) is { } d && ItemsControl.ContainerFromElement(List, d) is ListBoxItem { DataContext: StreetEntry s })
        {
            Choose(s);
            Edit.Focus();
            e.Handled = true;
        }
    }

    private void DropButton_Click(object sender, RoutedEventArgs e)
    {
        // A nyitott listán a gombra kattintás előbb bezárja a listát (StaysOpen=False): ne nyissuk újra.
        if (DropPopup.IsOpen || (DateTime.UtcNow - _closedAt).TotalMilliseconds < 300) { DropPopup.IsOpen = false; return; }
        Edit.Focus();
        OpenDropDown(all: true);
        if (!DropPopup.IsOpen)
        {
            Footer.Text = "";
            List.ItemsSource = null;
            ToolTipService.SetToolTip(DropButton, string.IsNullOrWhiteSpace(City)
                ? "Előbb adja meg az irányítószámot vagy a települést."
                : "Ehhez a településhez nincs közterület-jegyzék; írja be kézzel.");
        }
        else ToolTipService.SetToolTip(DropButton, "A település közterületei");
    }

    private void Edit_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        // A teljes megnevezés beírásakor (pl. „Kossuth Lajos utca”) a jelleget leválasztjuk, ha az még üres.
        if (string.IsNullOrWhiteSpace(StreetType) && StreetLookup.Exact(Source()?.StreetsFor(PostalCode, City) ?? Array.Empty<StreetEntry>(), Text) is { Type.Length: > 0 } x
            && !string.Equals(x.Name, Text, StringComparison.Ordinal))
            Choose(x);
    }

    private DateTime _closedAt;

    private void DropPopup_Closed(object? sender, EventArgs e)
    {
        List.SelectedIndex = -1;
        _closedAt = DateTime.UtcNow;
    }
}
