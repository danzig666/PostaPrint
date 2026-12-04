using PostaPrint.Core.Text;

namespace PostaPrint.Core.Model;

public sealed class AddressFormatOptions
{
    /// <summary>Kapcsolattartó neve megjelenjen-e a címben.</summary>
    public bool IncludeContact { get; set; } = true;
    /// <summary>Szervezeti egység megjelenjen-e.</summary>
    public bool IncludeDepartment { get; set; } = true;
    /// <summary>Külföldi címnél a település és az ország nagybetűs (Helyes címzés 1.2.3 d).</summary>
    public bool UppercaseForeignCityAndCountry { get; set; } = true;
    /// <summary>Külföldi címnél az ország angol neve is (ajánlott).</summary>
    public bool AddEnglishCountryName { get; set; } = true;
    /// <summary>Kapcsolattartó „Címzett: …” előtaggal vagy anélkül.</summary>
    public string ContactPrefix { get; set; } = "";
}

/// <summary>
/// Magyar postai címzés a Magyar Posta „Helyes címzés” útmutatója (4.0, 2026. május) szerint:
/// belföld: név → település → közterület, házszám (vagy Pf.) → irányítószám (utolsó, külön sor).
/// külföld: név → utcacím → irányítószám + település → ország.
/// </summary>
public static class AddressFormatter
{
    public static IReadOnlyList<string> RecipientLines(RecipientSnapshot r, AddressFormatOptions? o = null) =>
        Lines(r.Name, r.Department, r.ContactName, r.Address, o ?? new AddressFormatOptions());

    public static IReadOnlyList<string> SenderLines(SenderProfile s, AddressFormatOptions? o = null)
    {
        o ??= new AddressFormatOptions { IncludeContact = false };
        return Lines(s.Name, "", o.IncludeContact ? s.ContactName : "", s.MailingAddress, o);
    }

    public static IReadOnlyList<string> Lines(string name, string department, string contact, PostalAddress a, AddressFormatOptions o)
    {
        var lines = new List<string>();
        void Add(string? s)
        {
            var t = TextNormalizer.CleanLine(s);
            if (t.Length > 0) lines.Add(t);
        }

        // A név (és szervezeti egység, kapcsolattartó) több soros is lehet.
        foreach (var part in (name ?? "").Split('\n')) Add(part);
        if (o.IncludeDepartment) foreach (var part in (department ?? "").Split('\n')) Add(part);
        if (o.IncludeContact && !string.IsNullOrWhiteSpace(contact)) Add(o.ContactPrefix + contact);

        if (a.IsDomestic)
        {
            var city = TextNormalizer.CleanLine(a.City);
            if (!string.IsNullOrWhiteSpace(a.District)) city = $"{city} {TextNormalizer.CleanLine(a.District)}".Trim();
            Add(city);
            if (!string.IsNullOrWhiteSpace(a.PoBox))
                Add(PoBoxLine(a.PoBox));
            else
                Add(StreetLine(a));
            Add(a.PostalCode);
        }
        else
        {
            Add(string.IsNullOrWhiteSpace(a.ForeignStreetLine) ? StreetLine(a) : a.ForeignStreetLine);
            if (!string.IsNullOrWhiteSpace(a.PoBox)) Add(PoBoxLine(a.PoBox));
            var city = o.UppercaseForeignCityAndCountry ? a.City.ToUpperInvariant() : a.City;
            Add($"{a.PostalCode} {city}");
            var country = o.UppercaseForeignCityAndCountry ? a.Country.ToUpperInvariant() : a.Country;
            if (o.AddEnglishCountryName)
            {
                var en = Countries.EnglishName(a.Country);
                if (!string.IsNullOrEmpty(en) && !string.Equals(en, a.Country, StringComparison.OrdinalIgnoreCase))
                    country = $"{country} – {(o.UppercaseForeignCityAndCountry ? en.ToUpperInvariant() : en)}";
            }
            Add(country);
        }
        return lines;
    }

    /// <summary>Rövid címsor listákhoz: postafiók, külföldi utcasor (ország) vagy belföldi közterület.</summary>
    public static string DisplayStreet(PostalAddress a)
    {
        if (!string.IsNullOrWhiteSpace(a.PoBox)) return PoBoxLine(a.PoBox);
        if (a.IsDomestic) return StreetLine(a);
        var street = string.IsNullOrWhiteSpace(a.ForeignStreetLine) ? StreetLine(a) : a.ForeignStreetLine;
        return string.Join(", ", new[] { street, a.Country }.Where(x => !string.IsNullOrWhiteSpace(x)));
    }

    /// <summary>Közterület sora: „Fő utca 10. 2. em. 5.” vagy „hrsz. 1234/5”.</summary>
    public static string StreetLine(PostalAddress a)
    {
        var parts = new List<string>();
        var street = TextNormalizer.CleanLine($"{a.StreetName} {a.StreetType}");
        if (street.Length > 0) parts.Add(street);
        var house = NormalizeHouseNumber(a.HouseNumber);
        if (house.Length > 0) parts.Add(house);
        var detail = TextNormalizer.CleanLine(a.BuildingDetail);
        if (detail.Length > 0) parts.Add(detail);
        if (parts.Count == 0 && !string.IsNullOrWhiteSpace(a.ParcelNumber))
            return $"hrsz. {TextNormalizer.CleanLine(a.ParcelNumber)}";
        var line = string.Join(" ", parts);
        if (!string.IsNullOrWhiteSpace(a.ParcelNumber)) line = $"{line} (hrsz. {TextNormalizer.CleanLine(a.ParcelNumber)})";
        return line;
    }

    public static string PoBoxLine(string poBox)
    {
        var t = TextNormalizer.CleanLine(poBox);
        if (t.StartsWith("pf", StringComparison.OrdinalIgnoreCase) || t.StartsWith("postafiók", StringComparison.OrdinalIgnoreCase))
        {
            var digits = new string(t.SkipWhile(c => !char.IsDigit(c)).ToArray()).Trim();
            return $"Pf. {digits}";
        }
        return $"Pf. {t}";
    }

    /// <summary>
    /// Házszám: vezető nullák nélkül (2.9.3 e), magyar szokás szerint ponttal („10.”, „10/A.”).
    /// Ha a felhasználó már írásjellel zárta vagy szöveges kiegészítést írt, nem módosítja.
    /// </summary>
    public static string NormalizeHouseNumber(string? h)
    {
        var t = TextNormalizer.CleanLine(h);
        if (t.Length == 0) return "";
        var i = 0;
        while (i < t.Length - 1 && t[i] == '0' && char.IsDigit(t[i + 1])) i++;
        t = t[i..];
        var last = t[^1];
        if (char.IsDigit(last) || (char.IsLetter(last) && t.Length > 1 && (t[^2] == '/' || char.IsDigit(t[^2]))))
            t += ".";
        return t;
    }
}

public static class Countries
{
    private static readonly Dictionary<string, string> En = new(StringComparer.Ordinal)
    {
        ["ausztria"] = "Austria", ["nemetorszag"] = "Germany", ["szlovakia"] = "Slovakia", ["romania"] = "Romania",
        ["szerbia"] = "Serbia", ["horvatorszag"] = "Croatia", ["szlovenia"] = "Slovenia", ["ukrajna"] = "Ukraine",
        ["csehorszag"] = "Czech Republic", ["lengyelorszag"] = "Poland", ["olaszorszag"] = "Italy",
        ["franciaorszag"] = "France", ["spanyolorszag"] = "Spain", ["egyesult kiralysag"] = "United Kingdom",
        ["nagy britannia"] = "United Kingdom", ["hollandia"] = "Netherlands", ["belgium"] = "Belgium",
        ["svajc"] = "Switzerland", ["svedorszag"] = "Sweden", ["norvegia"] = "Norway", ["dania"] = "Denmark",
        ["finnorszag"] = "Finland", ["irorszag"] = "Ireland", ["portugalia"] = "Portugal", ["gorogorszag"] = "Greece",
        ["bulgaria"] = "Bulgaria", ["amerikai egyesult allamok"] = "United States of America", ["kanada"] = "Canada",
        ["luxemburg"] = "Luxembourg", ["liechtenstein"] = "Liechtenstein", ["torokorszag"] = "Turkey",
        ["izrael"] = "Israel", ["japan"] = "Japan", ["kina"] = "China", ["ausztralia"] = "Australia",
    };

    public static string EnglishName(string? hu) =>
        En.TryGetValue(TextNormalizer.SearchKey(hu), out var e) ? e : "";
}
