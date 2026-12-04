using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using PostaPrint.App.Services;
using PostaPrint.Core.Model;
using PostaPrint.Printing;

namespace PostaPrint.App.Views;

public sealed class IssueLine(string text, Severity severity)
{
    public string Text { get; } = text;
    public Brush Brush { get; } = severity switch
    {
        Severity.Error => (Brush)Application.Current.Resources["ErrorBrush"],
        Severity.Warning => (Brush)Application.Current.Resources["WarningBrush"],
        _ => (Brush)Application.Current.FindResource("TextFillColorSecondaryBrush"),
    };

    public static IEnumerable<IssueLine> From(IEnumerable<ValidationIssue> issues) => issues.Select(i => new IssueLine(i.ToString(), i.Severity));
}

/// <summary>Egy nyomtatási lépés: egy dokumentumtípus (egy vagy több küldemény oldalai) egy papírra/tálcára.</summary>
public sealed class PrintStep : INotifyPropertyChanged
{
    public required string Title { get; init; }
    public required PreparedDocument Document { get; init; }
    public PrintProfile Profile { get; set; } = new();
    public bool PrintBackground { get; set; }
    /// <summary>Kalibrációs tesztoldalhoz: a tárolt kalibráció helyett ez érvényes (pl. semleges).</summary>
    public PostaPrint.Core.Calibration.CalibrationProfile? CalibrationOverride { get; init; }
    public List<long> ShipmentIds { get; init; } = new();
    public PrintOutcome? Outcome { get; private set; }
    public bool Skipped { get; private set; }
    public string Message { get; private set; } = "";

    public string StateText => Skipped ? "Kihagyva" : Outcome switch
    {
        null => "Várakozik",
        PrintOutcome.Submitted => "Nyomtatási sorba küldve",
        PrintOutcome.Simulated => "Szimulálva (fájlba írva)",
        PrintOutcome.Failed => "Hiba: " + Message,
        PrintOutcome.Cancelled => "Megszakítva",
        _ => "",
    };

    public bool Done => Skipped || Outcome is PrintOutcome.Submitted or PrintOutcome.Simulated;

    public void SetResult(PrintOutcome o, string message) { Outcome = o; Message = message; Skipped = false; Raise(nameof(StateText)); }
    public void Skip() { Skipped = true; Raise(nameof(StateText)); }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Raise([CallerMemberName] string? n = null) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}

/// <summary>
/// Lépésenkénti nyomtatás papírcsere-szünetekkel. Minden lépés előtt megmutatja a tálcát, a behelyezés
/// módját és a figyelmeztetéseket; a „sorba küldve” és a „kinyomtatva” állapotot külön kezeli.
/// </summary>
public partial class PrintAllWindow : Window
{
    private readonly List<PrintStep> _steps;
    private readonly List<PrintProfile> _profiles;
    private bool _busy;
    private bool _updating;

    public PrintAllWindow(IEnumerable<PrintStep> steps)
    {
        InitializeComponent();
        _steps = steps.ToList();
        _profiles = App.Services.PrintProfiles.All().Select(x => x.Value).ToList();
        StepsList.ItemsSource = _steps;
        if (_steps.Count > 0) StepsList.SelectedIndex = 0;
        Closing += (_, e) => { if (_busy) e.Cancel = true; };
    }

    public IReadOnlyList<PrintStep> Steps => _steps;
    public bool AnySent => _steps.Any(s => s.Outcome is PrintOutcome.Submitted or PrintOutcome.Simulated);

    private PrintStep? Current => StepsList.SelectedItem as PrintStep;

    private void StepsList_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e) => ShowStep();

    private void ShowStep()
    {
        var s = Current;
        if (s == null) return;
        _updating = true;
        StepTitle.Text = $"{_steps.IndexOf(s) + 1}/{_steps.Count}: {s.Title}";
        var list = _profiles.Where(p => p.ForDocument == null || p.ForDocument == s.Document.Kind).ToList();
        if (!list.Any(p => p.Name == s.Profile.Name)) list.Insert(0, s.Profile);
        ProfileBox.ItemsSource = list;
        ProfileBox.SelectedItem = list.First(p => p.Name == s.Profile.Name);
        var hasBackground = s.Document.Template.Pages.Any(p => p.Background != null);
        BackgroundCheck.Visibility = hasBackground ? Visibility.Visible : Visibility.Collapsed;
        BackgroundCheck.IsChecked = s.PrintBackground;
        _updating = false;
        UpdateDetails();
        PrintButton.IsEnabled = !s.Done;
        SkipButton.IsEnabled = !s.Done;
        ResultText.Text = s.Outcome != null ? s.StateText : "";
    }

    private void UpdateDetails()
    {
        var s = Current!;
        var p = s.Profile;
        FeedText.Text = $"Nyomtató: {p.PrinterName}\nTálca: {(p.TrayDisplayName.Length > 0 ? p.TrayDisplayName : p.Feed.Tray)}   Papírtípus: {(p.MediaType.Length > 0 ? p.MediaType : "illesztő szerint")}   Elforgatás: {p.RotationDeg}°\n" +
                        $"Behelyezés: {p.Feed.Summary()}" + (p.Feed.Source.Length > 0 ? $"\nForrás: {p.Feed.Source}" : "");
        Guide.Feed = p.Feed;
        Guide.SheetSize = PrintDocumentBuilder.PhysicalSize(s.Document.Template.Size, p.RotationDeg);
        Guide.DocumentRotation = p.RotationDeg;
        var issues = App.Services.Documents.CheckJob(s.Document, p, null);
        var cal = s.CalibrationOverride ?? App.Services.Documents.CalibrationFor(p, s.Document.Template);
        if (!cal.IsNeutral)
            issues.Add(new ValidationIssue(Severity.Info, $"Kalibráció alkalmazva: X {cal.OffsetXMm:+0.0;-0.0} mm, Y {cal.OffsetYMm:+0.0;-0.0} mm, méretarány {cal.ScaleX:0.000}/{cal.ScaleY:0.000}, forgatás {cal.RotationDeg:0.00}°."));
        if (s.PrintBackground && s.Document.Rendered.Pages.Any(pg => pg.IsBackSide))
            issues.Add(new ValidationIssue(Severity.Info, p.Duplex
                ? "A nyomtatvány hátoldala a lap másik oldalára kerül (kétoldalas nyomtatás)."
                : "A nyomtatvány hátoldala külön lapként nyomtatódik: a hátoldalt a kinyomtatott előlap hátára kell nyomtatni (fordítsa meg a lapot), vagy válasszon kétoldalas profilt."));
        if (p.PrinterName == SimulatedPrintBackend.PrinterName)
            issues.Add(new ValidationIssue(Severity.Info, "Szimulált nyomtató: a feladat XPS- és PDF-fájlba kerül, papírra nem. Valódi nyomtatót a Nyomtatók oldalon rendelhet a dokumentumhoz."));
        WarningsList.ItemsSource = IssueLine.From(issues).ToList();
    }

    private void ProfileBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (_updating || Current == null || ProfileBox.SelectedItem is not PrintProfile p) return;
        Current.Profile = p.Clone();
        Current.PrintBackground = !p.PrePrinted && Current.Document.Template.Pages.Any(pg => pg.Background != null) && BackgroundCheck.IsChecked == true;
        UpdateDetails();
    }

    private void Background_Changed(object sender, RoutedEventArgs e)
    {
        if (_updating || Current == null) return;
        Current.PrintBackground = BackgroundCheck.IsChecked == true;
    }

    private async void Print_Click(object sender, RoutedEventArgs e)
    {
        var s = Current;
        if (s == null || _busy) return;
        var issues = App.Services.Documents.CheckJob(s.Document, s.Profile, null);
        if (issues.Any(i => i.Severity == Severity.Error))
        {
            var r = MessageBox.Show(this, "A nyomtatás előtti ellenőrzés hibát talált:\n\n" + string.Join("\n", issues.Where(i => i.Severity == Severity.Error).Select(i => "• " + i.Message)) +
                                          "\n\nBiztosan nyomtat? (A papír mérete nem lesz helyettesítve.)", "Ellenőrzés", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (r != MessageBoxResult.Yes) return;
        }
        _busy = true;
        PrintButton.IsEnabled = SkipButton.IsEnabled = CloseButton.IsEnabled = false;
        ResultText.Text = "Nyomtatás folyamatban…";
        try
        {
            var job = App.Services.Documents.BuildJob(s.Document, s.Profile, s.Title, s.PrintBackground);
            if (s.CalibrationOverride != null) job.Calibration = s.CalibrationOverride;
            job.Profile.Copies = Math.Max(1, s.Profile.Copies);
            var result = await App.Services.Printer.PrintAsync(job);
            var msg = result.Message + (result.Warnings.Count > 0 ? "\n" + string.Join("\n", result.Warnings.Select(w => "• " + w)) : "");
            s.SetResult(result.Outcome, msg);
            foreach (var id in s.ShipmentIds.DefaultIfEmpty(0))
                App.Services.Shipments.LogPrint(id == 0 ? null : id, s.Document.Kind.ToString(), s.Profile.PrinterName, result.Outcome.ToString(), msg);
            ResultText.Text = s.StateText + (msg.Length > 0 ? "\n" + msg : "");
            if (result.Outcome is PrintOutcome.Submitted or PrintOutcome.Simulated)
            {
                var next = _steps.FirstOrDefault(x => !x.Done);
                if (next != null) StepsList.SelectedItem = next;
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or System.Printing.PrintSystemException or UnauthorizedAccessException or ArgumentException)
        {
            s.SetResult(PrintOutcome.Failed, ex.Message);
            ResultText.Text = "Hiba: " + ex.Message;
            App.Log($"Nyomtatási hiba: {ex}");
        }
        finally
        {
            _busy = false;
            CloseButton.IsEnabled = true;
            PrintButton.IsEnabled = SkipButton.IsEnabled = Current is { Done: false };
        }
    }

    private void Skip_Click(object sender, RoutedEventArgs e)
    {
        Current?.Skip();
        var next = _steps.FirstOrDefault(x => !x.Done);
        if (next != null) StepsList.SelectedItem = next; else ShowStep();
    }

    private void Queue_Click(object sender, RoutedEventArgs e)
    {
        if (Current != null) App.Services.Printer.OpenQueueWindow(Current.Profile.PrinterName);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
