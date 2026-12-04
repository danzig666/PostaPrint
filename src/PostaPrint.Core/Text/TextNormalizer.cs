using System.Globalization;
using System.Text;

namespace PostaPrint.Core.Text;

/// <summary>Ékezetfüggetlen kereséshez és fájlnevekhez használt szövegnormalizálás.</summary>
public static class TextNormalizer
{
    /// <summary>Ékezetek eltávolítása (á→a, ő→o, ű→u …), a többi karakter változatlan.</summary>
    public static string RemoveAccents(string? s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var d = s.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(d.Length);
        foreach (var c in d)
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    /// <summary>Keresőkulcs: ékezet nélkül, kisbetűvel, egyszeres szóközökkel, írásjelek nélkül.</summary>
    public static string SearchKey(string? s)
    {
        var t = RemoveAccents(s).ToLowerInvariant();
        var sb = new StringBuilder(t.Length);
        var space = false;
        foreach (var c in t)
        {
            if (char.IsLetterOrDigit(c)) { sb.Append(c); space = false; }
            else if (!space && sb.Length > 0) { sb.Append(' '); space = true; }
        }
        return sb.ToString().TrimEnd();
    }

    /// <summary>Igaz, ha a keresőkifejezés minden szava előfordul a szövegben (ékezetfüggetlenül).</summary>
    public static bool MatchesAllWords(string haystackKey, string query)
    {
        var words = SearchKey(query).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.All(w => haystackKey.Contains(w, StringComparison.Ordinal));
    }

    /// <summary>Fájlnévbe illő szöveg: ékezet nélkül, szóköz helyett aláhúzás, tiltott karakterek nélkül.</summary>
    public static string FileSafe(string? s, int maxLength = 60)
    {
        var t = RemoveAccents(s).Trim();
        var sb = new StringBuilder();
        var underscore = false;
        foreach (var c in t)
        {
            if (char.IsLetterOrDigit(c) || c is '-' or '.')
            {
                sb.Append(c);
                underscore = false;
            }
            else if (!underscore && sb.Length > 0)
            {
                sb.Append('_');
                underscore = true;
            }
        }
        var r = sb.ToString().Trim('_', '.');
        if (r.Length > maxLength) r = r[..maxLength].TrimEnd('_', '.');
        return r;
    }

    /// <summary>Szöveg egységesítése: whitespace összevonása, nem törő szóközök cseréje.</summary>
    public static string CleanLine(string? s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var t = s.Replace(' ', ' ').Replace('\t', ' ').Replace('–', '-').Trim();
        while (t.Contains("  ", StringComparison.Ordinal)) t = t.Replace("  ", " ", StringComparison.Ordinal);
        return t;
    }
}
