using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using PostaPrint.App.Services;
using PostaPrint.App.ViewModels;
using PostaPrint.Core.Calibration;
using PostaPrint.Core.Geometry;
using PostaPrint.Core.Model;
using PostaPrint.Printing;
using PostaPrint.Rendering;
using PostaPrint.Templates;

namespace PostaPrint.App.Views;

/// <summary>
/// Kalibrációs varázsló: tesztoldal kalibráció nélkül → mérés olvasási helyzetben → korrekció
/// (logikai → fizikai lap átszámítással) → ellenőrző nyomat → mentés a pontos kulcsra.
/// </summary>
public partial class CalibrationWindow : Window
{
    private static readonly CultureInfo Hu = CultureInfo.GetCultureInfo("hu-HU");
    private bool _loading = true;

    public CalibrationWindow(PrintProfile? initial)
    {
        InitializeComponent();
        var docs = App.Services.Documents;
        var profiles = App.Services.PrintProfiles.All().Select(x => x.Value).ToList();
        if (profiles.Count == 0)
            profiles.Add(docs.ProfileFor(DocumentKind.PostingReceipt));
        ProfileBox.ItemsSource = profiles;
        ProfileBox.SelectedItem = profiles.FirstOrDefault(p => p.Name == initial?.Name) ?? profiles[0];

        var targets = new List<Choice<DocumentTemplate>>
        {
            new(BuiltInTemplates.PostingReceipt(), "Feladóvevény (165 × 119 mm)"),
            new(BuiltInTemplates.Cn07(), "CN 07 tértivevény (153 × 105,8 mm)"),
        };
        targets.AddRange(EnvelopeSizes.BuiltIn.Select(e => new Choice<DocumentTemplate>(BuiltInTemplates.Envelope(e), $"Boríték {e.DisplayName}")));
        targets.Add(new Choice<DocumentTemplate>(BuiltInTemplates.WindowInsertA4(), "A4 (címirat, etikettív)"));
        targets.AddRange(App.Services.Templates.User.Select(t => new Choice<DocumentTemplate>(t, $"Saját: {t.Name}")));
        TemplateBox.ItemsSource = targets;
        var kind = (ProfileBox.SelectedItem as PrintProfile)?.ForDocument;
        TemplateBox.SelectedItem = targets.FirstOrDefault(t => t.Value.Kind == kind) ?? targets[0];
        _loading = false;
        UpdateTarget();
    }

    private PrintProfile Profile => (PrintProfile)ProfileBox.SelectedItem;
    private DocumentTemplate Target => ((Choice<DocumentTemplate>)TemplateBox.SelectedItem).Value;
    private Rotation Rot => PageRotation.Normalize(Profile.RotationDeg);
    private CalibrationGeometry Geo => CalibrationGeometry.For(Target.Size);

    private CalibrationKey Key()
    {
        var k = App.Services.Documents.CalibrationKeyFor(Profile, Target);
        return GeneralCheck.IsChecked == true ? k with { TemplateId = "*" } : k;
    }

    private void Target_Changed(object sender, RoutedEventArgs e)
    {
        if (!_loading) UpdateTarget();
    }

    private void UpdateTarget()
    {
        var key = Key();
        KeyText.Text = $"Tárolási kulcs: {key}\nForgatás a lapon: {Profile.RotationDeg}°. A mért értékeket a program a fizikai lapra számítja át.";
        var g = Geo;
        NominalText.Text = string.Format(Hu, "Névleges értékek: „A” kereszt X = {0:0.0} mm, Y = {1:0.0} mm; vízszintes szakasz {2:0} mm, függőleges szakasz {3:0} mm. Lapméret: {4:0.#} × {5:0.#} mm.",
            g.RefA.X, g.RefA.Y, g.HorizontalLength, g.VerticalLength, Target.Size.Width, Target.Size.Height);
        MAx.Text = g.RefA.X.ToString("0.0", Hu); MAy.Text = g.RefA.Y.ToString("0.0", Hu);
        MLx.Text = g.HorizontalLength.ToString("0.0", Hu); MLy.Text = g.VerticalLength.ToString("0.0", Hu);
        // A tárolt (fizikai) korrekció visszaszámítása logikai helyzetbe a megjelenítéshez.
        var stored = App.Services.Calibrations.Get(key) ?? CalibrationProfile.None;
        var inverse = Rot switch { Rotation.R90 => Rotation.R270, Rotation.R270 => Rotation.R90, _ => Rot };
        ShowLogical(CalibrationCalculator.LogicalToPhysical(stored, inverse));
        ResultText.Text = stored.IsNeutral ? "Ehhez a kulcshoz még nincs kalibráció." : $"Tárolt kalibráció ({stored.MeasuredAt:yyyy.MM.dd}).";
    }

    private void ShowLogical(CalibrationProfile p)
    {
        COx.Text = p.OffsetXMm.ToString("0.0", Hu);
        COy.Text = p.OffsetYMm.ToString("0.0", Hu);
        CSx.Text = p.ScaleX.ToString("0.0000", Hu);
        CSy.Text = p.ScaleY.ToString("0.0000", Hu);
        CRot.Text = p.RotationDeg.ToString("0.000", Hu);
    }

    private static double Num(TextBox t)
    {
        var s = t.Text.Trim().Replace('.', ',');
        if (double.TryParse(s, NumberStyles.Float, Hu, out var v)) return v;
        throw new FormatException($"Érvénytelen szám: „{t.Text}”");
    }

    private CalibrationProfile ReadLogical() => new()
    {
        OffsetXMm = Num(COx), OffsetYMm = Num(COy), ScaleX = Num(CSx), ScaleY = Num(CSy), RotationDeg = Num(CRot),
        Feed = Profile.Feed.LeadingEdge, PaperRotation = Rot, MeasuredAt = DateTime.Now,
    };

    private void Compute_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var g = Geo;
            var p = CalibrationCalculator.FromMeasurements(Target.Size,
                g.RefA.X, Num(MAx), g.RefA.Y, Num(MAy),
                g.HorizontalLength, Num(MLx), g.VerticalLength, Num(MLy),
                Num(MSkew), g.HorizontalLength);
            ShowLogical(p);
            ResultText.Text = "Korrekció kiszámítva. Készítsen ellenőrző nyomatot, majd mentse.";
        }
        catch (Exception ex) when (ex is FormatException or ArgumentException)
        {
            ResultText.Text = ex.Message;
        }
    }

    private void Step_Click(object sender, RoutedEventArgs e)
    {
        var tag = (string)((Button)sender).Tag;
        var box = tag[0] == 'x' ? COx : COy;
        try
        {
            var v = Num(box) + (tag[1] == '+' ? 0.1 : -0.1);
            box.Text = Units.RoundTenth(v).ToString("0.0", Hu);
        }
        catch (FormatException) { box.Text = "0,0"; }
    }

    private void Reset_Click(object sender, RoutedEventArgs e) => ShowLogical(CalibrationProfile.None);

    private void PrintTest(CalibrationProfile physical, string title)
    {
        var t = BuiltInTemplates.CalibrationPage(Target.Size, title);
        var doc = App.Services.Documents.PrepareTemplate(t, new DocumentData(), RenderLayers.Print);
        var step = new PrintStep
        {
            Title = $"{title} – {Target.Size.Width:0.#} × {Target.Size.Height:0.#} mm",
            Document = doc with { Kind = DocumentKind.CalibrationPage },
            Profile = Profile.Clone(),
            CalibrationOverride = physical,
        };
        new PrintAllWindow(new[] { step }) { Owner = this, Title = title }.ShowDialog();
    }

    private void PrintTest_Click(object sender, RoutedEventArgs e) => PrintTest(CalibrationProfile.None, "Kalibrációs tesztoldal");

    private void PrintVerify_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var physical = CalibrationCalculator.LogicalToPhysical(ReadLogical().Validate(), Rot);
            PrintTest(physical, "Ellenőrző nyomat (korrekcióval)");
        }
        catch (Exception ex) when (ex is FormatException or ArgumentOutOfRangeException) { ResultText.Text = ex.Message; }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var physical = CalibrationCalculator.LogicalToPhysical(ReadLogical().Validate(), Rot);
            App.Services.Calibrations.Save(Key(), physical);
            ResultText.Text = $"Mentve: {Key()}";
        }
        catch (Exception ex) when (ex is FormatException or ArgumentOutOfRangeException) { ResultText.Text = ex.Message; }
    }
}
