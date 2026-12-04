using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using PostaPrint.App.Views;

namespace PostaPrint.App;

public sealed record NavItem(string Key, string Title, string Icon, Func<FrameworkElement> Factory);

public partial class MainWindow : Window
{
    private readonly Dictionary<string, FrameworkElement> _pages = new();
    private readonly List<NavItem> _items;

    public MainWindow()
    {
        InitializeComponent();
        VersionText.Text = $"v{typeof(App).Assembly.GetName().Version?.ToString(3)}";
        var p = App.Services.Paths;
        DataDirText.Text = (p.IsPortable ? "Hordozható mód – " : "Adatok: ") + p.DataDirectory;

        _items = new List<NavItem>
        {
            new("shipment", "Új küldemény", "", () => new ShipmentPage()),
            new("envelope", "Borítéknyomtatás", "", () => new ShipmentPage(envelopeOnly: true)),
            new("forms", "Postai nyomtatványok", "", () => new FormsPage()),
            new("bulk", "Tömeges levelezés", "", () => new BulkPage()),
            new("addresses", "Címjegyzék", "", () => new AddressBookPage()),
            new("senders", "Feladók", "", () => new SendersPage()),
            new("register", "Küldeménynapló", "", () => new RegisterPage()),
            new("templates", "Sablonszerkesztő", "", () => new TemplateEditorPage()),
            new("printers", "Nyomtatók és kalibráció", "", () => new PrintersPage()),
            new("tracking", "Azonosítók, ePostakönyv", "", () => new TrackingPage()),
            new("settings", "Beállítások és mentés", "", () => new SettingsPage()),
        };
        Nav.ItemsSource = _items;
        Nav.SelectedIndex = 0;

        CommandBindings.Add(new CommandBinding(ApplicationCommands.New, (_, _) => Route(pg => pg.New(), "shipment")));
        CommandBindings.Add(new CommandBinding(ApplicationCommands.Save, (_, _) => Route(pg => pg.Save())));
        CommandBindings.Add(new CommandBinding(ApplicationCommands.Print, (_, _) => Route(pg => pg.Print())));
        CommandBindings.Add(new CommandBinding(ApplicationCommands.SaveAs, (_, _) => Route(pg => pg.ExportPdf())));
        CommandBindings.Add(new CommandBinding(ApplicationCommands.Find, (_, _) => Route(pg => pg.Find(), "addresses")));
        // Ctrl+Z / Ctrl+Y: szövegmezőben a mező saját visszavonása marad, egyébként az oldalé.
        PreviewKeyDown += (_, e) =>
        {
            if (Keyboard.Modifiers != ModifierKeys.Control || Keyboard.FocusedElement is TextBox) return;
            if (e.Key == Key.Z && Current is IPage z && z.Undo()) e.Handled = true;
            if (e.Key == Key.Y && Current is IPage y && y.Redo()) e.Handled = true;
        };
        Closing += MainWindow_Closing;
    }

    private FrameworkElement? Current => Host.Content as FrameworkElement;

    private void Route(Func<IPage, bool> action, string? fallbackPage = null)
    {
        if (Current is IPage p && action(p)) return;
        if (fallbackPage != null)
        {
            Navigate(fallbackPage);
            if (Current is IPage q) action(q);
        }
    }

    public void Navigate(string key)
    {
        var i = _items.FindIndex(x => x.Key == key);
        if (i >= 0) Nav.SelectedIndex = i;
    }

    /// <summary>Az aktuális küldemény-oldal előnézeti fülének kiválasztása (--tab kapcsoló).</summary>
    public void SelectPreviewTab(string tab)
    {
        if (Current is ShipmentPage sp) sp.SelectTab(tab);
    }

    /// <summary>Navigálás és az oldal elérése (pl. küldemény megnyitása a naplóból).</summary>
    public T? NavigateTo<T>(string key) where T : FrameworkElement
    {
        Navigate(key);
        return Current as T;
    }

    private void Nav_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Nav.SelectedItem is not NavItem item) return;
        if (!_pages.TryGetValue(item.Key, out var page))
        {
            page = item.Factory();
            _pages[item.Key] = page;
        }
        Host.Content = page;
        if (page is IPage p) p.OnShown();
    }

    private void MainWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        foreach (var p in _pages.Values.OfType<IUnsavedChanges>())
        {
            if (!p.HasUnsavedChanges) continue;
            var r = MessageBox.Show(this, $"{p.UnsavedDescription}\n\nKilép mentés nélkül?", "Nem mentett módosítás", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (r != MessageBoxResult.Yes) { e.Cancel = true; return; }
        }
    }
}

public interface IUnsavedChanges
{
    bool HasUnsavedChanges { get; }
    string UnsavedDescription { get; }
}
