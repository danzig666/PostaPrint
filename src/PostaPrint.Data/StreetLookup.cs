using System.Globalization;
using System.IO.Compression;
using System.Text;
using PostaPrint.Core.Text;

namespace PostaPrint.Data;

/// <summary>Közterület-javaslat: név, jelleg és az irányítószámai (ha ismertek).</summary>
public sealed record StreetEntry(string Name, string Type, IReadOnlyList<string> Codes)
{
    public string Display => Type.Length > 0 ? $"{Name} {Type}" : Name;
    /// <summary>A lista második oszlopa: az irányítószám(ok), ha a település több körzetre oszlik.</summary>
    public string Detail => Codes.Count == 0 ? "" : Codes.Count <= 3 ? string.Join(", ", Codes) : $"{string.Join(", ", Codes.Take(3))} …";
    public override string ToString() => Display;
}

/// <summary>
/// Utcanév-tár az azonnali javaslatokhoz. Két forrás:
/// <list type="bullet">
/// <item>a Magyar Posta utcajegyzéke (Budapest, Miskolc, Debrecen, Szeged, Pécs, Győr) – pontos, közterületenként
/// irányítószámmal; ahol van, kizárólag ezt használjuk;</item>
/// <item>az OpenStreetMapből előállított országos lista (© OpenStreetMap-közreműködők, ODbL 1.0) – a többi
/// település; az irányítószám az OSM körzethatárai szerint, ami lehet hiányos.</item>
/// </list>
/// A javaslat csak segítség: a felhasználó bármilyen közterületet beírhat.
/// </summary>
public sealed class StreetLookup
{
    private sealed class City
    {
        public bool Official;
        public readonly Dictionary<(string Name, string Type), SortedSet<string>> Streets = new();
    }

    private Dictionary<string, City> _cities = new();
    private static readonly CultureInfo Hu = CultureInfo.GetCultureInfo("hu-HU");

    /// <summary>A település irányítószámai (a <see cref="PostalCodeLookup"/>-ból); egy kódú településnél a kód nem szűr.</summary>
    public Func<string, IReadOnlyList<string>> CodesForCity { get; set; } = _ => Array.Empty<string>();

    public bool IsLoaded => _cities.Count > 0;
    public int CityCount => _cities.Count;

    public void Load(IEnumerable<(string Code, string City, string Name, string Type)> official, string? osmFile)
    {
        var cities = new Dictionary<string, City>();
        void Add(string code, string city, string name, string type, bool isOfficial)
        {
            name = name.Trim();
            city = city.Trim();
            if (name.Length == 0 || city.Length == 0) return;
            var key = TextNormalizer.SearchKey(city);
            if (!cities.TryGetValue(key, out var c)) cities[key] = c = new City { Official = isOfficial };
            if (c.Official != isOfficial) return; // a Posta adatai felülírják az OSM-et
            var k = (name, PostaPrint.Core.Model.StreetTypes.Normalize(type));
            if (!c.Streets.TryGetValue(k, out var codes)) c.Streets[k] = codes = new SortedSet<string>(StringComparer.Ordinal);
            if (code.Length == 4) codes.Add(code);
        }
        foreach (var r in official) Add(r.Code, r.City, r.Name, r.Type, true);
        if (osmFile != null && File.Exists(osmFile))
            foreach (var r in ReadTsv(osmFile)) Add(r.Code, r.City, r.Name, r.Type, false);
        _cities = cities;
    }

    /// <summary>A gzip-elt TSV (irányítószám, település, név, jelleg) beolvasása; # kezdetű sor megjegyzés.</summary>
    public static IEnumerable<(string Code, string City, string Name, string Type)> ReadTsv(string path)
    {
        using var fs = File.OpenRead(path);
        Stream s = path.EndsWith(".gz", StringComparison.OrdinalIgnoreCase) ? new GZipStream(fs, CompressionMode.Decompress) : fs;
        using var reader = new StreamReader(s, Encoding.UTF8);
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line[0] == '#') continue;
            var p = line.Split('\t');
            if (p.Length < 3) continue;
            yield return (p[0], p[1], p[2], p.Length > 3 ? p[3] : "");
        }
    }

    /// <summary>
    /// A település (és ha megadták, az irányítószám) közterületei, ábécérendben. Ha az irányítószámhoz nem
    /// tartozik ismert utca (pl. hiányzó OSM-körzet), a település összes utcáját adja.
    /// </summary>
    public IReadOnlyList<StreetEntry> StreetsFor(string? code, string? city)
    {
        if (string.IsNullOrWhiteSpace(city) || !_cities.TryGetValue(TextNormalizer.SearchKey(city), out var c))
            return Array.Empty<StreetEntry>();
        code = (code ?? "").Trim();
        IEnumerable<KeyValuePair<(string Name, string Type), SortedSet<string>>> all = c.Streets;
        var filter = code.Length == 4 && (c.Official || CodesForCity(city).Count > 1);
        if (filter)
        {
            var hit = c.Streets.Where(kv => kv.Value.Contains(code)).ToList();
            if (hit.Count > 0)
                // Az OSM-ben irányítószám nélküli utcák is maradjanak (nem tudjuk, melyik körzetbe esnek).
                all = c.Official ? hit : hit.Concat(c.Streets.Where(kv => kv.Value.Count == 0));
        }
        return all.Select(kv => new StreetEntry(kv.Key.Name, kv.Key.Type, kv.Value.ToList()))
            .OrderBy(e => e.Display, StringComparer.Create(Hu, ignoreCase: true))
            .ToList();
    }

    /// <summary>
    /// Javaslatok a beírt szövegre: előbb az elejére illeszkedők, majd a bármely szó elejére illeszkedők, végül
    /// a tartalmazók (ékezet- és kisbetűfüggetlenül). Üres szövegre az első <paramref name="max"/> utca.
    /// </summary>
    public static IReadOnlyList<StreetEntry> Filter(IReadOnlyList<StreetEntry> streets, string? typed, int max = 100)
    {
        var q = TextNormalizer.SearchKey(typed);
        if (q.Length == 0) return streets.Take(max).ToList();
        var ranked = new List<(int Rank, StreetEntry E)>();
        foreach (var e in streets)
        {
            var k = TextNormalizer.SearchKey(e.Display);
            var i = k.IndexOf(q, StringComparison.Ordinal);
            if (i < 0) continue;
            ranked.Add((i == 0 ? 0 : k[i - 1] is ' ' or '-' or '.' ? 1 : 2, e));
        }
        return ranked.OrderBy(r => r.Rank).Select(r => r.E).Take(max).ToList();
    }

    /// <summary>Pontos egyezés a teljes megnevezésre (pl. „Kossuth Lajos utca”) – a név és a jelleg szétválasztásához.</summary>
    public static StreetEntry? Exact(IReadOnlyList<StreetEntry> streets, string? typed)
    {
        var q = TextNormalizer.SearchKey(typed);
        return q.Length == 0 ? null : streets.FirstOrDefault(e => TextNormalizer.SearchKey(e.Display) == q);
    }
}
