using System.Text;
using System.Text.RegularExpressions;

namespace PostaPrint.Core.Text;

/// <summary>
/// Testreszabható fájlnévsablon. Helyőrzők: {datum}, {ido}, {felado}, {cimzett}, {telepules},
/// {dokumentum}, {meret}, {projekt}, {iktatoszam}, {azonosito}, {belso}.
/// Példa: „{datum}_{felado}_{cimzett}_{dokumentum}_{meret}” →
/// 2026-12-04_KoszeghyArt_Mintavaros_Onkormanyzat_Boritek_C5.pdf
/// </summary>
public static partial class FileNameTemplate
{
    public const string Default = "{datum}_{felado}_{cimzett}_{dokumentum}_{meret}";

    [GeneratedRegex(@"\{(?<k>[a-z]+)\}")]
    private static partial Regex Placeholder();

    public static string Build(string template, IReadOnlyDictionary<string, string?> values, string extension = ".pdf")
    {
        var t = string.IsNullOrWhiteSpace(template) ? Default : template;
        var s = Placeholder().Replace(t, m =>
        {
            var k = m.Groups["k"].Value;
            if (!values.TryGetValue(k, out var v) || string.IsNullOrWhiteSpace(v)) return "";
            return k is "datum" or "ido" ? v.Trim() : TextNormalizer.FileSafe(v, 50);
        });
        // Üres helyőrzők miatt keletkező ismételt elválasztók eltávolítása.
        var sb = new StringBuilder();
        foreach (var c in s)
        {
            if (Path.GetInvalidFileNameChars().Contains(c)) continue;
            if (c == '_' && (sb.Length == 0 || sb[^1] == '_')) continue;
            sb.Append(c);
        }
        var name = sb.ToString().Trim('_', ' ', '.');
        if (name.Length == 0) name = "dokumentum";
        if (name.Length > 150) name = name[..150];
        return name + extension;
    }

    /// <summary>Ütközés esetén „_2”, „_3” … utótag.</summary>
    public static string MakeUnique(string directory, string fileName)
    {
        var path = Path.Combine(directory, fileName);
        if (!File.Exists(path)) return path;
        var stem = Path.GetFileNameWithoutExtension(fileName);
        var ext = Path.GetExtension(fileName);
        for (var i = 2; i < 10000; i++)
        {
            var p = Path.Combine(directory, $"{stem}_{i}{ext}");
            if (!File.Exists(p)) return p;
        }
        throw new IOException("Nem található szabad fájlnév.");
    }

    /// <summary>Almappák: cég / projekt / dátum szerint (beállítható).</summary>
    public static string SubFolder(bool bySender, bool byProject, bool byDate, string? sender, string? project, DateTime date)
    {
        var parts = new List<string>();
        if (bySender && !string.IsNullOrWhiteSpace(sender)) parts.Add(TextNormalizer.FileSafe(sender, 40));
        if (byProject && !string.IsNullOrWhiteSpace(project)) parts.Add(TextNormalizer.FileSafe(project, 40));
        if (byDate) parts.Add(date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
        return Path.Combine(parts.ToArray());
    }
}
