using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using PostaPrint.App.Services;
using PostaPrint.Data;

namespace PostaPrint.App;

public partial class App : Application
{
    private static AppServices? _services;
    private static string _logDirectory = Path.Combine(Path.GetTempPath(), "PostaPrint");

    /// <summary>Az alkalmazás szolgáltatásai (indítás után mindig elérhető).</summary>
    public static AppServices Services => _services ?? throw new InvalidOperationException("Az alkalmazás még nem indult el.");

    public static bool IsInitialized => _services != null;

    /// <summary>Teszteléshez és hordozható módhoz: a szolgáltatások beállítása egy adott adatkönyvtárral.</summary>
    public static void Initialize(AppPaths paths)
    {
        _services = new AppServices(paths);
        _logDirectory = paths.LogDirectory;
    }

    public static void Log(string message)
    {
        try
        {
            Directory.CreateDirectory(_logDirectory);
            File.AppendAllText(Path.Combine(_logDirectory, $"postaprint-{DateTime.Today:yyyyMMdd}.log"),
                $"{DateTime.Now:HH:mm:ss} {message}{Environment.NewLine}");
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // A WPF az Application konstruktorában maga ütemezi a Startup eseményt. Ha a szolgáltatásokat a
        // befogadó kód (pl. teszt) már beállította, nem nyitunk ablakot és nem nyúlunk az alapértelmezett adatkönyvtárhoz.
        if (_services != null) return;
        var hu = CultureInfo.GetCultureInfo("hu-HU");
        CultureInfo.DefaultThreadCurrentCulture = hu;
        CultureInfo.DefaultThreadCurrentUICulture = hu;
        Thread.CurrentThread.CurrentCulture = hu;
        Thread.CurrentThread.CurrentUICulture = hu;
        FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement),
            new FrameworkPropertyMetadata(System.Windows.Markup.XmlLanguage.GetLanguage("hu-HU")));

        DispatcherUnhandledException += OnUnhandled;
        // A dátumválasztó angol helyőrző szövege helyett magyar.
        EventManager.RegisterClassHandler(typeof(System.Windows.Controls.DatePicker), FrameworkElement.LoadedEvent, new RoutedEventHandler((sender, _) =>
            PostaPrint.App.Services.UiHelpers.LocalizeDatePicker((System.Windows.Controls.DatePicker)sender)));
        // Nagy méretezésnél / kis felbontásnál az ablak se lógjon le a képernyőről.
        PostaPrint.App.Services.WindowFit.Register();
        AppDomain.CurrentDomain.UnhandledException += (_, a) => Log($"Kezeletlen hiba: {a.ExceptionObject}");
        TaskScheduler.UnobservedTaskException += (_, a) => { Log($"Feladathiba: {a.Exception}"); a.SetObserved(); };

        // Parancssor: --data <könyvtár> (külön adatkönyvtár, pl. bemutatóhoz), --screenshot <fájl> (önellenőrzés).
        string? dataDir = null;
        for (var i = 0; i < e.Args.Length - 1; i++)
            if (e.Args[i] == "--data") dataDir = e.Args[i + 1];

        try
        {
            Initialize(AppPaths.Resolve(dataDir));
        }
        catch (Exception ex) when (ex is NotSupportedException or IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException or InvalidOperationException)
        {
            MessageBox.Show($"Az adatkönyvtár nem nyitható meg:\n\n{ex.Message}", "PostaPrint", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        string? screenshot = null, page = null, theme = null, tab = null, size = null;
        for (var i = 0; i < e.Args.Length - 1; i++)
        {
            if (e.Args[i] == "--screenshot") screenshot = e.Args[i + 1];
            if (e.Args[i] == "--page") page = e.Args[i + 1];
            if (e.Args[i] == "--theme") theme = e.Args[i + 1];
            if (e.Args[i] == "--tab") tab = e.Args[i + 1];
            if (e.Args[i] == "--size") size = e.Args[i + 1];
        }

        ApplyTheme(theme == "dark" ? AppTheme.Dark : theme == "light" ? AppTheme.Light : Services.Settings.Theme);
        var window = new MainWindow();
        MainWindow = window;
        // --size SZxM (önellenőrzés): kis képernyő utánzása, a megadott (DIP) méretű ablakkal.
        if (size?.Split('x') is [var sw, var sh] && double.TryParse(sw, out var w) && double.TryParse(sh, out var h))
        {
            window.MinWidth = Math.Min(window.MinWidth, w); window.MinHeight = Math.Min(window.MinHeight, h);
            window.Width = w; window.Height = h;
        }
        window.Show();
        if (page != null) window.Navigate(page);
        if (tab != null && (window.Content as FrameworkElement) != null) window.SelectPreviewTab(tab);
        if (screenshot != null) SelfCheck.CaptureAndExit(window, screenshot);
        else window.Dispatcher.BeginInvoke(async () => await OfficialFormsUi.OfferOnStartupAsync(window), System.Windows.Threading.DispatcherPriority.ApplicationIdle);

        // Automatikus biztonsági mentés a háttérben (nem akadályozza a munkát).
        Task.Run(() => Services.RunAutoBackupIfDue());
        // Beépített irányítószám-adatbázis (első indításkor vagy programfrissítés után), a háttérben.
        Task.Run(() =>
        {
            Services.EnsureBuiltInPostalCodes();
            // Utcanév-javaslatok (Posta-utcajegyzék + OpenStreetMap); az irányítószámok után, mert azokra épít.
            Services.EnsureStreets();
        });
    }

    public static void ApplyTheme(AppTheme theme)
    {
#pragma warning disable WPF0001
        Current.ThemeMode = theme switch
        {
            AppTheme.Light => ThemeMode.Light,
            AppTheme.Dark => ThemeMode.Dark,
            _ => ThemeMode.System,
        };
#pragma warning restore WPF0001
    }

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log($"Hiba: {e.Exception}");
        MessageBox.Show($"Váratlan hiba történt. A művelet nem fejeződött be, az adatok nem sérültek.\n\n{e.Exception.Message}\n\nRészletek a naplóban.",
            "PostaPrint – hiba", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
