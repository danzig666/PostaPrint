using System.Windows;
using PostaPrint.Core.Model;
using PostaPrint.Templates;

namespace PostaPrint.App.Services;

/// <summary>
/// A hivatalos nyomtatványok (háttér-PDF-ek) hiányának felismerése és egylépéses letöltése, hogy az
/// előnézet mindenhol a valódi nyomtatványt mutassa a kitöltött adatok alatt.
/// </summary>
public static class OfficialFormsUi
{
    public static string Directory => App.Services.Paths.OfficialFormsDirectory;

    public static IReadOnlyList<OfficialForm> Missing() =>
        OfficialForm.All.Where(f => !File.Exists(f.LocalPath(Directory))).ToList();

    /// <summary>A dokumentumtípushoz tartozó hivatalos nyomtatvány (ha van ilyen).</summary>
    public static OfficialForm? FormFor(DocumentKind kind) => kind switch
    {
        DocumentKind.PostingReceipt => OfficialForm.All.First(f => f.TemplateId == BuiltInTemplates.PostingReceiptId),
        DocumentKind.InternationalReturnReceipt => OfficialForm.All.First(f => f.TemplateId == BuiltInTemplates.Cn07Id),
        _ => null,
    };

    public static bool IsMissing(DocumentKind kind) => FormFor(kind) is { } f && !File.Exists(f.LocalPath(Directory));

    /// <summary>Az összes hiányzó nyomtatvány letöltése a posta.hu dokumentált URL-jeiről. Visszaadja, sikerült-e mind.</summary>
    public static async Task<bool> DownloadMissingAsync(Window? owner)
    {
        var missing = Missing();
        if (missing.Count == 0) return true;
        var report = new List<string>();
        var ok = true;
        foreach (var f in missing)
        {
            try
            {
                var problems = await f.DownloadAsync(Directory);
                report.Add(problems.Count == 0 ? $"✓ {f.Number} – {f.Title}" : $"! {f.Number}: {string.Join(" ", problems)}");
                ok &= File.Exists(f.LocalPath(Directory));
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException or UnauthorizedAccessException)
            {
                ok = false;
                report.Add($"✗ {f.Number}: {ex.Message}");
            }
        }
        var text = "Hivatalos nyomtatványok letöltése:\n\n" + string.Join("\n", report) +
                   (ok ? "" : "\n\nA hiányzó nyomtatványt böngészőben is letöltheti, majd a Postai nyomtatványok oldalon importálhatja.");
        if (owner != null) MessageBox.Show(owner, text, "PostaPrint", MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
        else MessageBox.Show(text, "PostaPrint");
        return ok;
    }

    /// <summary>Első indításkor (egyszer) felajánlja a hiányzó nyomtatványok letöltését.</summary>
    public static async Task OfferOnStartupAsync(Window owner)
    {
        var s = App.Services.Settings;
        if (s.OfficialFormsOffered) return;
        var missing = Missing();
        s.OfficialFormsOffered = true;
        App.Services.SaveSettings(s);
        if (missing.Count == 0) return;
        var list = string.Join("\n", missing.Select(f => $"• {f.Number} – {f.Title}"));
        var r = MessageBox.Show(owner,
            $"Az előnézet és a teljes nyomtatvány nyomtatása a Magyar Posta hivatalos nyomtatványait használja háttérként. Ezek még nincsenek letöltve:\n\n{list}\n\n" +
            "Letöltsem most őket a posta.hu-ról? (Csak ezt a két PDF-et kéri le, más adatot nem küld.)\n\nKésőbb a Postai nyomtatványok oldalon is letöltheti őket.",
            "Hivatalos nyomtatványok", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r == MessageBoxResult.Yes) await DownloadMissingAsync(owner);
    }
}
