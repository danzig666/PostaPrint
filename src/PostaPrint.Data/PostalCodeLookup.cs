using PostaPrint.Core.Text;

namespace PostaPrint.Data;

/// <summary>Irányítószám-találat: település és (ha van) településrész / budapesti kerület.</summary>
public sealed record PostalPlace(string Code, string City, string Part)
{
    public string Display => Part.Length > 0 ? $"{City} ({Part})" : City;
}

/// <summary>
/// Memóriában tartott irányítószám-tár az azonnali kitöltéshez (minden billentyűleütésnél kérdezhető).
/// Az adatbázis postal_codes táblájából töltődik; importálás után <see cref="Reload"/>.
/// </summary>
public sealed class PostalCodeLookup(PostalCodeRepository repo)
{
    private Dictionary<string, List<PostalPlace>> _byCode = new();
    private Dictionary<string, List<string>> _byCity = new();

    public bool IsLoaded => _byCode.Count > 0;

    public void Reload()
    {
        var byCode = new Dictionary<string, List<PostalPlace>>();
        var byCity = new Dictionary<string, List<string>>();
        foreach (var (code, city, part) in repo.All())
        {
            if (!byCode.TryGetValue(code, out var l)) byCode[code] = l = new();
            if (!l.Any(p => p.City == city && p.Part == part)) l.Add(new PostalPlace(code, city, part));
            var key = TextNormalizer.SearchKey(city);
            if (!byCity.TryGetValue(key, out var codes)) byCity[key] = codes = new();
            if (!codes.Contains(code)) codes.Add(code);
        }
        foreach (var c in byCity.Values) c.Sort(StringComparer.Ordinal);
        _byCode = byCode;
        _byCity = byCity;
    }

    /// <summary>Az irányítószámhoz tartozó települések (különböző nevek, ábécérendben).</summary>
    public IReadOnlyList<string> CitiesFor(string? code)
    {
        var c = (code ?? "").Trim();
        return _byCode.TryGetValue(c, out var l) ? l.Select(p => p.City).Distinct().OrderBy(x => x, StringComparer.CurrentCulture).ToList() : Array.Empty<string>();
    }

    public IReadOnlyList<PostalPlace> PlacesFor(string? code) =>
        _byCode.TryGetValue((code ?? "").Trim(), out var l) ? l : Array.Empty<PostalPlace>();

    /// <summary>A település irányítószámai (ékezetfüggetlen egyezéssel).</summary>
    public IReadOnlyList<string> CodesFor(string? city) =>
        _byCity.TryGetValue(TextNormalizer.SearchKey(city), out var l) ? l : Array.Empty<string>();

    /// <summary>null = nincs adat / ismeretlen helyzet; true/false = a település illik-e az irányítószámhoz.</summary>
    public bool? Matches(string code, string city)
    {
        if (!IsLoaded) return null;
        var cities = CitiesFor(code);
        if (cities.Count == 0) return false;
        var k = TextNormalizer.SearchKey(city);
        return cities.Any(x => TextNormalizer.SearchKey(x) == k || k.StartsWith(TextNormalizer.SearchKey(x), StringComparison.Ordinal));
    }
}
