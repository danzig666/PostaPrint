using System.Text.RegularExpressions;
using PostaPrint.Core.Text;

namespace PostaPrint.Core.Model;

public static partial class AddressValidator
{
    [GeneratedRegex(@"^\d{4}$")]
    private static partial Regex HuPostcode();

    /// <summary>Opcionális irányítószám-ellenőrző (importált irányítószám-adatbázisból).</summary>
    public static Func<string, string, bool?>? PostcodeCityCheck { get; set; }

    public static IReadOnlyList<ValidationIssue> Validate(PostalAddress a)
    {
        var issues = new List<ValidationIssue>();
        if (a.IsDomestic)
        {
            if (string.IsNullOrWhiteSpace(a.PostalCode))
                issues.Add(new(Severity.Error, "Hiányzik az irányítószám.", nameof(a.PostalCode)));
            else if (!HuPostcode().IsMatch(a.PostalCode.Trim()))
                issues.Add(new(Severity.Error, "A belföldi irányítószám 4 számjegyből áll.", nameof(a.PostalCode)));
            else if (a.PostalCode.Trim()[0] == '0')
                issues.Add(new(Severity.Error, "Belföldi irányítószám nem kezdődhet 0-val.", nameof(a.PostalCode)));

            if (string.IsNullOrWhiteSpace(a.City))
                issues.Add(new(Severity.Error, "Hiányzik a település.", nameof(a.City)));

            var hasStreet = !string.IsNullOrWhiteSpace(a.StreetName);
            var hasPoBox = !string.IsNullOrWhiteSpace(a.PoBox);
            var hasParcel = !string.IsNullOrWhiteSpace(a.ParcelNumber);
            if (!hasStreet && !hasPoBox && !hasParcel)
                issues.Add(new(Severity.Error, "Adjon meg közterületet, helyrajzi számot vagy postafiókot.", nameof(a.StreetName)));
            if (hasStreet && string.IsNullOrWhiteSpace(a.HouseNumber) && !hasParcel)
                issues.Add(new(Severity.Warning, "Hiányzik a házszám.", nameof(a.HouseNumber)));
            if (hasStreet && string.IsNullOrWhiteSpace(a.StreetType) && !StreetTypes.EndsWithType(a.StreetName))
                issues.Add(new(Severity.Warning, "Hiányzik a közterület jellege (utca, út, tér …).", nameof(a.StreetType)));
            if (hasStreet && hasPoBox)
                issues.Add(new(Severity.Info, "Postafiók esetén a postafiók sora kerül a címbe, az utcacím nem (Helyes címzés 2.8 e).", nameof(a.PoBox)));
            if (!string.IsNullOrWhiteSpace(a.HouseNumber) && a.HouseNumber.Trim().StartsWith('0'))
                issues.Add(new(Severity.Warning, "Vezető nullás házszám gépi feldolgozásra alkalmatlan; a program nulla nélkül nyomtatja.", nameof(a.HouseNumber)));
            if (StreetTypes.IsForbiddenAbbreviation(a.StreetType))
                issues.Add(new(Severity.Warning, "Az „út”, „útja”, „sétány”, „tér”, „tere” nem rövidíthető (Helyes címzés 2.8 d).", nameof(a.StreetType)));

            if (PostcodeCityCheck != null && HuPostcode().IsMatch(a.PostalCode.Trim()) && !string.IsNullOrWhiteSpace(a.City))
            {
                var ok = PostcodeCityCheck(a.PostalCode.Trim(), a.City.Trim());
                if (ok == false)
                    issues.Add(new(Severity.Warning, "Az irányítószám és a település nem egyezik az irányítószám-adatbázissal.", nameof(a.PostalCode)));
            }
        }
        else
        {
            if (string.IsNullOrWhiteSpace(a.City))
                issues.Add(new(Severity.Error, "Hiányzik a település.", nameof(a.City)));
            if (string.IsNullOrWhiteSpace(a.ForeignStreetLine) && string.IsNullOrWhiteSpace(a.StreetName) && string.IsNullOrWhiteSpace(a.PoBox))
                issues.Add(new(Severity.Warning, "Hiányzik az utcacím.", nameof(a.ForeignStreetLine)));
            if (string.IsNullOrWhiteSpace(a.PostalCode))
                issues.Add(new(Severity.Warning, "Hiányzik az irányítószám.", nameof(a.PostalCode)));
        }
        if (TextNormalizer.RemoveAccents(a.City) == a.City && LooksLikeHungarianWithoutAccents(a.City))
            issues.Add(new(Severity.Info, "Ékezet nélkül írt cím gépi feldolgozásra alkalmatlan lehet (2.9.3 d).", nameof(a.City)));
        return issues;
    }

    private static bool LooksLikeHungarianWithoutAccents(string city)
    {
        var k = TextNormalizer.SearchKey(city);
        return k is "szekesfehervar" or "gyor" or "pecs" or "nyiregyhaza" or "bekescsaba" or "veszprem" or "szombathely" or "kecskemet" or "szekszard" or "salgotarjan" or "godollo" or "erd" or "vac" or "sopron" or "kaposvar" or "eger" or "tatabanya" or "miskolc" or "szolnok" or "zalaegerszeg";
    }
}

public static class StreetTypes
{
    /// <summary>Gyakori közterület-jellegek (a KSH jegyzéke alapján, nem teljes).</summary>
    public static readonly string[] Common =
    {
        "utca", "út", "útja", "tér", "tere", "köz", "körút", "sor", "sétány", "fasor", "park", "rakpart",
        "lakótelep", "dűlő", "sugárút", "liget", "lejtő", "lépcső", "határút", "kert", "major", "tanya",
        "telep", "udvar", "átjáró", "hegy", "domb", "part", "kapu", "sikátor", "árok", "zug", "ösvény",
        "dűlőút", "országút", "pincesor", "puszta", "kertsor", "mélyút", "tető", "erdősor",
    };

    private static readonly Dictionary<string, string> Abbrev = new(StringComparer.Ordinal)
    {
        ["u"] = "u.", ["u."] = "u.", ["krt"] = "krt.", ["krt."] = "krt.", ["ltp"] = "ltp.", ["ltp."] = "ltp.",
    };

    public static bool IsKnown(string? s)
    {
        var k = Text.TextNormalizer.SearchKey(s);
        return Common.Any(c => Text.TextNormalizer.SearchKey(c) == k) || Abbrev.ContainsKey(k) || Abbrev.ContainsKey(k + ".");
    }

    /// <summary>A közterület-név már tartalmazza-e a jelleget (pl. „Fő utca”).</summary>
    public static bool EndsWithType(string? streetName)
    {
        var words = (streetName ?? "").Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return words.Length > 1 && IsKnown(words[^1]);
    }

    public static bool IsForbiddenAbbreviation(string? type)
    {
        var t = (type ?? "").Trim().ToLowerInvariant();
        return t is "ú." or "u.t." or "sét." or "stny." or "t." or "tr.";
    }

    /// <summary>A beírt jelleget egységesíti (pl. „u” → „u.”, „Utca” → „utca”).</summary>
    public static string Normalize(string? s)
    {
        var t = (s ?? "").Trim();
        if (t.Length == 0) return "";
        var k = t.ToLowerInvariant();
        if (Abbrev.TryGetValue(k, out var a)) return a;
        var match = Common.FirstOrDefault(c => string.Equals(c, k, StringComparison.Ordinal));
        return match ?? k;
    }
}
