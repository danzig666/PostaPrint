using System.Text.RegularExpressions;
using PostaPrint.Core.Text;

namespace PostaPrint.Core.Model;

public sealed class ParsedAddress
{
    public string Name { get; set; } = "";
    public string Department { get; set; } = "";
    public string ContactName { get; set; } = "";
    public PostalAddress Address { get; set; } = new();
    public string Email { get; set; } = "";
    public string Phone { get; set; } = "";
    /// <summary>Sorok, amelyeket nem sikerült egyértelműen besorolni.</summary>
    public List<string> Unassigned { get; } = new();
    public List<string> Notes { get; } = new();
    /// <summary>0..1 közötti becslés; mentés előtt mindig kézi ellenőrzés szükséges.</summary>
    public double Confidence { get; set; }
}

/// <summary>
/// E-mailből vagy dokumentumból kimásolt, több soros cím felbontása mezőkre.
/// Heurisztikus: az eredményt a felületen a felhasználó ellenőrzi mentés előtt.
/// </summary>
public static partial class AddressParser
{
    [GeneratedRegex(@"^(?<irsz>[1-9]\d{3})\s*,?\s+(?<city>[\p{L}][\p{L}\s\.\-]*?)\s*(?:,\s*(?<rest>.+))?$")]
    private static partial Regex PostcodeCityLine();

    [GeneratedRegex(@"^(?<city>[\p{L}][\p{L}\s\.\-]*?)\s*,?\s+(?<irsz>[1-9]\d{3})$")]
    private static partial Regex CityPostcodeLine();

    [GeneratedRegex(@"^(?<irsz>[1-9]\d{3})$")]
    private static partial Regex PostcodeOnly();

    [GeneratedRegex(@"^(?:pf\.?|postafi[oó]k)\s*:?\s*(?<n>\d+)\.?$", RegexOptions.IgnoreCase)]
    private static partial Regex PoBoxLine();

    [GeneratedRegex(@"^(?:hrsz\.?|helyrajzi\s+sz[aá]m)\s*:?\s*(?<n>[\d/]+)", RegexOptions.IgnoreCase)]
    private static partial Regex ParcelLine();

    [GeneratedRegex(@"[\w.+\-]+@[\w\-]+(\.[\w\-]+)+")]
    private static partial Regex EmailRx();

    [GeneratedRegex(@"(?:\+36|06)[\s\-/]?\(?\d{1,2}\)?[\s\-/]?\d{3}[\s\-]?\d{3,4}")]
    private static partial Regex PhoneRx();

    [GeneratedRegex(@"^(?:budapest)\s+(?<d>[IVXL]+\.?|\d{1,2}\.)\s*(?:ker(?:ület)?\.?)?$", RegexOptions.IgnoreCase)]
    private static partial Regex BudapestDistrict();

    private static readonly string[] DepartmentWords =
    {
        "hivatal", "osztály", "iroda", "főosztály", "titkárság", "igazgatóság", "részleg", "csoport", "szolgálat", "kirendeltség",
    };

    private static readonly string[] ContactPrefixes =
    {
        "dr.", "dr ", "címzett:", "címzett ", "kapcsolattartó:", "kezelő:", "ügyintéző:", "figyelmébe:", "részére:",
    };

    private static readonly string[] ForeignCountryHints =
    {
        "austria", "ausztria", "germany", "deutschland", "németország", "slovakia", "szlovákia", "romania", "románia",
        "serbia", "szerbia", "croatia", "horvátország", "slovenia", "szlovénia", "ukraine", "ukrajna",
    };

    public static ParsedAddress Parse(string text)
    {
        var result = new ParsedAddress();
        var raw = (text ?? "").Replace("\r", "").Split('\n')
            .Select(TextNormalizer.CleanLine)
            .Where(l => l.Length > 0)
            .ToList();

        // Egy soros, vesszővel tagolt cím: szétbontjuk.
        if (raw.Count == 1 && raw[0].Contains(','))
            raw = raw[0].Split(',').Select(TextNormalizer.CleanLine).Where(l => l.Length > 0).ToList();

        var score = 0.0;
        var nameLines = new List<string>();
        var a = result.Address;

        foreach (var original in raw)
        {
            var line = original.TrimEnd(',', ';');
            var em = EmailRx().Match(line);
            if (em.Success) { result.Email = em.Value; line = line.Replace(em.Value, "").Trim(' ', ',', ';', ':'); if (line.Length == 0 || IsLabelOnly(line)) continue; }
            var ph = PhoneRx().Match(line);
            if (ph.Success) { result.Phone = ph.Value; line = line.Replace(ph.Value, "").Trim(' ', ',', ';', ':'); if (line.Length == 0 || IsLabelOnly(line)) continue; }

            Match m;
            if ((m = PoBoxLine().Match(line)).Success) { a.PoBox = m.Groups["n"].Value; score += 0.2; continue; }
            if ((m = ParcelLine().Match(line)).Success) { a.ParcelNumber = m.Groups["n"].Value; score += 0.1; continue; }
            if ((m = PostcodeOnly().Match(line)).Success && string.IsNullOrEmpty(a.PostalCode)) { a.PostalCode = m.Groups["irsz"].Value; score += 0.25; continue; }

            if ((m = PostcodeCityLine().Match(line)).Success && string.IsNullOrEmpty(a.PostalCode))
            {
                a.PostalCode = m.Groups["irsz"].Value;
                SetCity(a, m.Groups["city"].Value);
                score += 0.35;
                if (m.Groups["rest"].Success) TryStreet(a, m.Groups["rest"].Value, ref score);
                continue;
            }
            if ((m = CityPostcodeLine().Match(line)).Success && string.IsNullOrEmpty(a.PostalCode) && !LooksLikeStreet(line))
            {
                a.PostalCode = m.Groups["irsz"].Value;
                SetCity(a, m.Groups["city"].Value);
                score += 0.35;
                continue;
            }
            if (string.IsNullOrEmpty(a.StreetName) && LooksLikeStreet(line))
            {
                TryStreet(a, line, ref score);
                continue;
            }
            if (ForeignCountryHints.Any(h => string.Equals(TextNormalizer.SearchKey(h), TextNormalizer.SearchKey(line), StringComparison.Ordinal)))
            {
                a.Country = line;
                continue;
            }
            if (string.Equals(TextNormalizer.SearchKey(line), "magyarorszag", StringComparison.Ordinal)) continue;

            // Település külön sorban (helyes címzés sorrend: név, település, utca, irsz.)
            if (string.IsNullOrEmpty(a.City) && nameLines.Count > 0 && IsLikelyCityOnly(line))
            {
                SetCity(a, line);
                score += 0.15;
                continue;
            }
            nameLines.Add(line);
        }

        // Név / szervezeti egység / kapcsolattartó szétosztása.
        foreach (var l in nameLines)
        {
            var lower = l.ToLowerInvariant();
            var prefix = ContactPrefixes.FirstOrDefault(p => lower.StartsWith(p, StringComparison.Ordinal));
            if (prefix != null && result.Name.Length > 0)
            {
                result.ContactName = prefix.EndsWith(':') ? l[prefix.Length..].Trim() : l;
                continue;
            }
            if (result.Name.Length == 0) { result.Name = l; continue; }
            if (result.Department.Length == 0 && DepartmentWords.Any(w => lower.Contains(w, StringComparison.Ordinal)))
            {
                result.Department = l;
                continue;
            }
            if (result.ContactName.Length == 0 && LooksLikePersonName(l)) { result.ContactName = l; continue; }
            if (result.Department.Length == 0) { result.Department = l; continue; }
            result.Unassigned.Add(l);
        }

        if (result.Name.Length > 0) score += 0.15;
        result.Confidence = Math.Min(1.0, score);
        if (string.IsNullOrEmpty(a.PostalCode)) result.Notes.Add("Nem található irányítószám.");
        if (string.IsNullOrEmpty(a.City)) result.Notes.Add("Nem található település.");
        if (string.IsNullOrEmpty(a.StreetName) && string.IsNullOrEmpty(a.PoBox) && string.IsNullOrEmpty(a.ParcelNumber))
            result.Notes.Add("Nem található közterület, postafiók vagy helyrajzi szám.");
        if (result.Unassigned.Count > 0) result.Notes.Add("Néhány sort nem sikerült besorolni – ellenőrizze.");
        return result;
    }

    private static bool IsLabelOnly(string s) =>
        s.TrimEnd(':').ToLowerInvariant() is "e-mail" or "email" or "tel" or "tel." or "telefon" or "mobil";

    private static void SetCity(PostalAddress a, string city)
    {
        var c = TextNormalizer.CleanLine(city).TrimEnd(',', '.');
        var d = BudapestDistrict().Match(c);
        if (d.Success) { a.City = "Budapest"; a.District = d.Groups["d"].Value.TrimEnd('.') + "."; return; }
        a.City = c;
    }

    private static bool IsLikelyCityOnly(string line)
    {
        if (line.Any(char.IsDigit) && !BudapestDistrict().IsMatch(line)) return false;
        var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length > 3) return false;
        var lower = line.ToLowerInvariant();
        if (DepartmentWords.Any(w => lower.Contains(w, StringComparison.Ordinal))) return false;
        if (lower.Contains("kft", StringComparison.Ordinal) || lower.Contains("bt", StringComparison.Ordinal) ||
            lower.Contains("zrt", StringComparison.Ordinal) || lower.Contains("önkormányzat", StringComparison.Ordinal))
            return false;
        return char.IsUpper(line[0]);
    }

    private static bool LooksLikePersonName(string l)
    {
        var w = l.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return w.Length is >= 2 and <= 4 && w.All(x => x.Length > 0 && char.IsUpper(x[0])) && !l.Any(char.IsDigit);
    }

    public static bool LooksLikeStreet(string line)
    {
        var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length < 2) return false;
        for (var i = 1; i < words.Length; i++)
        {
            var w = words[i].TrimEnd(',', ';');
            if (StreetTypes.IsKnown(w) && (i + 1 < words.Length ? char.IsDigit(words[i + 1][0]) || words[i + 1].Length <= 4 : true))
                return true;
        }
        return false;
    }

    private static void TryStreet(PostalAddress a, string line, ref double score)
    {
        var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 1; i < words.Length; i++)
        {
            var w = words[i].TrimEnd(',', ';');
            if (!StreetTypes.IsKnown(w)) continue;
            a.StreetName = string.Join(" ", words[..i]);
            a.StreetType = StreetTypes.Normalize(w);
            var rest = words[(i + 1)..];
            if (rest.Length > 0)
            {
                a.HouseNumber = rest[0].TrimEnd(',');
                if (rest.Length > 1) a.BuildingDetail = string.Join(" ", rest[1..]);
            }
            score += 0.3;
            return;
        }
        a.StreetName = line;
        score += 0.1;
    }
}
