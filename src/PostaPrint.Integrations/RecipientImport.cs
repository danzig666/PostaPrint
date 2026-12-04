using System.Text;
using PostaPrint.Core.Model;
using PostaPrint.Core.Text;

namespace PostaPrint.Integrations;

/// <summary>Importálható célmezők.</summary>
public enum ImportField
{
    Ignore,
    Name,
    Department,
    Contact,
    PostalCode,
    City,
    District,
    StreetName,
    StreetType,
    HouseNumber,
    BuildingDetail,
    ParcelNumber,
    PoBox,
    Country,
    /// <summary>Teljes utcasor (pl. „Fő utca 10.”), amit a program bont fel.</summary>
    StreetLine,
    /// <summary>Teljes cím egy cellában (több sor vagy vesszővel tagolt).</summary>
    FullAddress,
    Email,
    Phone,
    Category,
    Note,
    Project,
    FileNumber,
    InternalReference,
    TrackingNumber,
    ShipmentKind,
    Services,
    EnvelopeSize,
}

public static class ImportFieldNames
{
    public static string Display(ImportField f) => f switch
    {
        ImportField.Ignore => "(kihagyás)",
        ImportField.Name => "Név / szervezet",
        ImportField.Department => "Szervezeti egység",
        ImportField.Contact => "Kapcsolattartó",
        ImportField.PostalCode => "Irányítószám",
        ImportField.City => "Település",
        ImportField.District => "Kerület / településrész",
        ImportField.StreetName => "Közterület neve",
        ImportField.StreetType => "Közterület jellege",
        ImportField.HouseNumber => "Házszám",
        ImportField.BuildingDetail => "Épület, lépcsőház, emelet, ajtó",
        ImportField.ParcelNumber => "Helyrajzi szám",
        ImportField.PoBox => "Postafiók",
        ImportField.Country => "Ország",
        ImportField.StreetLine => "Utca, házszám (egy cellában)",
        ImportField.FullAddress => "Teljes cím (egy cellában)",
        ImportField.Email => "E-mail",
        ImportField.Phone => "Telefon",
        ImportField.Category => "Kategória",
        ImportField.Note => "Megjegyzés",
        ImportField.Project => "Projekt",
        ImportField.FileNumber => "Iktatószám",
        ImportField.InternalReference => "Belső hivatkozási szám",
        ImportField.TrackingNumber => "Postai küldeményazonosító",
        ImportField.ShipmentKind => "Küldeménytípus",
        ImportField.Services => "Szolgáltatások",
        ImportField.EnvelopeSize => "Borítékméret",
        _ => f.ToString(),
    };

    private static readonly (ImportField Field, string[] Keys)[] Guesses =
    {
        (ImportField.Name, new[] { "nev", "cimzett", "cimzett neve", "szervezet", "cegnev", "ceg", "megnevezes", "name", "organization", "company", "cimzett_nev" }),
        (ImportField.Department, new[] { "szervezeti egyseg", "osztaly", "egyseg", "department", "hivatal" }),
        (ImportField.Contact, new[] { "kapcsolattarto", "ugyintezo", "contact", "figyelmebe" }),
        (ImportField.PostalCode, new[] { "irsz", "iranyitoszam", "irszam", "zip", "postcode", "postal code", "cimzett_irsz" }),
        (ImportField.City, new[] { "telepules", "varos", "helyseg", "city", "town", "cimzett_hely" }),
        (ImportField.District, new[] { "kerulet", "telepulesresz", "district" }),
        (ImportField.StreetName, new[] { "kozterulet", "kozterulet neve", "utca neve", "cimzett_kozterulet_nev" }),
        (ImportField.StreetType, new[] { "kozterulet jellege", "jelleg", "cimzett_kozterulet_jelleg" }),
        (ImportField.HouseNumber, new[] { "hazszam", "hsz", "house number", "cimzett_hazszam" }),
        (ImportField.BuildingDetail, new[] { "epulet", "emelet", "ajto", "lepcsohaz", "epulet lepcsohaz emelet ajto" }),
        (ImportField.ParcelNumber, new[] { "hrsz", "helyrajzi szam" }),
        (ImportField.PoBox, new[] { "postafiok", "pf", "cimzett_postafiok" }),
        (ImportField.Country, new[] { "orszag", "country" }),
        (ImportField.StreetLine, new[] { "utca", "cim", "utca hazszam", "street", "address", "kozelebbi cim", "cimzett_kozelebbi_cim" }),
        (ImportField.FullAddress, new[] { "teljes cim", "postai cim", "full address" }),
        (ImportField.Email, new[] { "email", "e mail", "mail", "cimzett_email" }),
        (ImportField.Phone, new[] { "telefon", "tel", "phone", "mobil", "cimzett_telefon" }),
        (ImportField.Category, new[] { "kategoria", "tipus", "category" }),
        (ImportField.Note, new[] { "megjegyzes", "note", "comment" }),
        (ImportField.Project, new[] { "projekt", "project", "munka" }),
        (ImportField.FileNumber, new[] { "iktatoszam", "ikt", "iktato" }),
        (ImportField.InternalReference, new[] { "belso hivatkozas", "hivatkozasi szam", "sajat azonosito", "sajat_azonosito" }),
        (ImportField.TrackingNumber, new[] { "kuldemenyazonosito", "azonosito", "ragszam", "tracking", "azonosito szam" }),
        (ImportField.ShipmentKind, new[] { "kuldemeny tipusa", "kuldemenytipus" }),
        (ImportField.Services, new[] { "szolgaltatasok", "kulonszolgaltatas", "kulonszolgok" }),
        (ImportField.EnvelopeSize, new[] { "boritek", "boritekmeret", "meret" }),
    };

    /// <summary>Oszlopnév alapján javasolt hozzárendelés.</summary>
    public static ImportField Guess(string header)
    {
        var k = TextNormalizer.SearchKey(header).Replace('_', ' ');
        foreach (var (f, keys) in Guesses)
            if (keys.Any(x => TextNormalizer.SearchKey(x).Replace('_', ' ') == k)) return f;
        foreach (var (f, keys) in Guesses)
            if (keys.Any(x => x.Length >= 4 && k.Contains(TextNormalizer.SearchKey(x), StringComparison.Ordinal))) return f;
        return ImportField.Ignore;
    }
}

/// <summary>Menthető importprofil: oszlopnév → mező, és a beolvasási beállítások.</summary>
public sealed class ImportProfile
{
    public string Name { get; set; } = "";
    public Dictionary<string, ImportField> Mapping { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public bool HasHeader { get; set; } = true;
    public string Delimiter { get; set; } = "";
    public string SheetName { get; set; } = "";
    public RecipientCategory DefaultCategory { get; set; }
}

public sealed class ImportRow
{
    public int RowNumber { get; init; }
    public Recipient Recipient { get; init; } = new();
    public Dictionary<ImportField, string> Extra { get; } = new();
    public List<ValidationIssue> Issues { get; } = new();
    public bool Include { get; set; } = true;
    public bool IsDuplicateInFile { get; set; }
    public bool IsDuplicateInAddressBook { get; set; }
    public long? ExistingRecipientId { get; set; }
    public bool HasErrors => Issues.Any(i => i.Severity == Severity.Error);
    public string IssueSummary => string.Join("; ", Issues.Select(i => i.Message));
    public string Status => HasErrors ? "Hibás" : IsDuplicateInFile || IsDuplicateInAddressBook ? "Duplikátum?" : Issues.Count > 0 ? "Figyelmeztetés" : "Rendben";
}

public static class RecipientImporter
{
    public static Dictionary<int, ImportField> AutoMap(TabularData t, ImportProfile? profile = null)
    {
        var map = new Dictionary<int, ImportField>();
        for (var i = 0; i < t.Headers.Count; i++)
        {
            if (profile != null && profile.Mapping.TryGetValue(t.Headers[i], out var f)) map[i] = f;
            else map[i] = ImportFieldNames.Guess(t.Headers[i]);
        }
        // Egy mező csak egyszer szerepeljen automatikusan (kivéve kihagyás).
        foreach (var dup in map.Where(kv => kv.Value != ImportField.Ignore).GroupBy(kv => kv.Value).Where(g => g.Count() > 1))
            foreach (var kv in dup.Skip(1)) map[kv.Key] = ImportField.Ignore;
        return map;
    }

    public static List<ImportRow> Convert(TabularData t, IReadOnlyDictionary<int, ImportField> map, RecipientCategory defaultCategory = RecipientCategory.Egyeb)
    {
        var result = new List<ImportRow>();
        for (var r = 0; r < t.Rows.Count; r++)
        {
            var rec = new Recipient { Category = defaultCategory };
            var a = new PostalAddress();
            rec.Addresses.Add(a);
            var row = new ImportRow { RowNumber = r + 1 + 1, Recipient = rec };
            foreach (var (col, field) in map)
            {
                var v = TextNormalizer.CleanLine(t.Cell(r, col));
                if (v.Length == 0 || field == ImportField.Ignore) continue;
                switch (field)
                {
                    case ImportField.Name: rec.Name = Append(rec.Name, v); break;
                    case ImportField.Department: rec.Department = v; break;
                    case ImportField.Contact: rec.ContactName = v; break;
                    case ImportField.PostalCode: a.PostalCode = NormalizePostcode(v); break;
                    case ImportField.City: a.City = v; break;
                    case ImportField.District: a.District = v; break;
                    case ImportField.StreetName: a.StreetName = v; break;
                    case ImportField.StreetType: a.StreetType = StreetTypes.Normalize(v); break;
                    case ImportField.HouseNumber: a.HouseNumber = v; break;
                    case ImportField.BuildingDetail: a.BuildingDetail = Append(a.BuildingDetail, v); break;
                    case ImportField.ParcelNumber: a.ParcelNumber = v; break;
                    case ImportField.PoBox: a.PoBox = v; break;
                    case ImportField.Country: a.Country = CountryNames.IsHungary(v) ? "" : v; break;
                    case ImportField.StreetLine: ApplyStreetLine(a, v); break;
                    case ImportField.FullAddress: ApplyFullAddress(rec, a, t.Cell(r, col)); break;
                    case ImportField.Email: rec.Email = v; break;
                    case ImportField.Phone: rec.Phone = v; break;
                    case ImportField.Category: rec.Category = RecipientCategoryNames.Parse(v); break;
                    case ImportField.Note: rec.Note = v; break;
                    default: row.Extra[field] = v; break;
                }
            }
            if (string.IsNullOrWhiteSpace(rec.Name))
                row.Issues.Add(new(Severity.Error, "Hiányzó név."));
            row.Issues.AddRange(AddressValidator.Validate(a).Where(i => i.Severity != Severity.Info));
            if (row.Extra.TryGetValue(ImportField.TrackingNumber, out var tn))
            {
                var ta = TrackingNumbers.Analyze(tn);
                if (!ta.IsValid) row.Issues.Add(new(Severity.Warning, "Küldeményazonosító: " + ta.Message));
            }
            result.Add(row);
        }
        MarkDuplicates(result);
        return result;
    }

    public static void MarkDuplicates(List<ImportRow> rows)
    {
        foreach (var g in rows.GroupBy(r => DuplicateKey(r.Recipient)).Where(g => g.Count() > 1))
            foreach (var r in g.Skip(1)) r.IsDuplicateInFile = true; // az első előfordulás marad, a többi kizárható
    }

    public static string DuplicateKey(Recipient r)
    {
        var a = r.Addresses.FirstOrDefault() ?? new PostalAddress();
        return TextNormalizer.SearchKey($"{r.Name} {r.Department} {a.PostalCode} {a.City} {a.StreetName} {a.HouseNumber} {a.PoBox}");
    }

    private static string Append(string a, string b) => a.Length == 0 ? b : a + " " + b;

    private static string NormalizePostcode(string v)
    {
        var digits = new string(v.Where(char.IsLetterOrDigit).ToArray());
        // Excelből számként érkező „1036.0” vagy „H-1036”.
        if (digits.StartsWith('H') && digits.Length == 5) digits = digits[1..];
        if (v.EndsWith(".0", StringComparison.Ordinal)) digits = v[..^2];
        return digits.Length > 0 ? digits : v;
    }

    private static void ApplyStreetLine(PostalAddress a, string v)
    {
        if (v.StartsWith("pf", StringComparison.OrdinalIgnoreCase) || v.StartsWith("postafiók", StringComparison.OrdinalIgnoreCase))
        {
            a.PoBox = new string(v.Where(char.IsDigit).ToArray());
            return;
        }
        var p = AddressParser.Parse("X\n" + v);
        if (!string.IsNullOrEmpty(p.Address.StreetName))
        {
            a.StreetName = p.Address.StreetName;
            a.StreetType = p.Address.StreetType;
            a.HouseNumber = p.Address.HouseNumber;
            if (!string.IsNullOrEmpty(p.Address.BuildingDetail)) a.BuildingDetail = p.Address.BuildingDetail;
            if (!string.IsNullOrEmpty(p.Address.ParcelNumber)) a.ParcelNumber = p.Address.ParcelNumber;
        }
        else a.StreetName = v;
    }

    private static void ApplyFullAddress(Recipient rec, PostalAddress a, string raw)
    {
        var p = AddressParser.Parse(raw);
        if (string.IsNullOrEmpty(rec.Name) && !string.IsNullOrEmpty(p.Name) && !string.IsNullOrEmpty(p.Address.City)) rec.Name = p.Name;
        var pa = p.Address;
        if (!string.IsNullOrEmpty(pa.PostalCode)) a.PostalCode = pa.PostalCode;
        if (!string.IsNullOrEmpty(pa.City)) a.City = pa.City;
        if (!string.IsNullOrEmpty(pa.District)) a.District = pa.District;
        if (!string.IsNullOrEmpty(pa.StreetName)) { a.StreetName = pa.StreetName; a.StreetType = pa.StreetType; a.HouseNumber = pa.HouseNumber; a.BuildingDetail = pa.BuildingDetail; }
        if (!string.IsNullOrEmpty(pa.PoBox)) a.PoBox = pa.PoBox;
        if (!string.IsNullOrEmpty(pa.ParcelNumber)) a.ParcelNumber = pa.ParcelNumber;
        if (!string.IsNullOrEmpty(pa.Country)) a.Country = pa.Country;
    }

    // ------------------------------------------------------------------ Export

    public static readonly string[] ExportHeaders =
    {
        "Név", "Szervezeti egység", "Kapcsolattartó", "Kategória", "Kedvenc", "Cím megnevezése", "Irányítószám", "Település", "Kerület",
        "Közterület neve", "Közterület jellege", "Házszám", "Épület, lépcsőház, emelet, ajtó", "Helyrajzi szám", "Postafiók", "Ország",
        "E-mail", "Telefon", "Megjegyzés",
    };

    public static IEnumerable<IReadOnlyList<string>> ExportRows(IEnumerable<Recipient> recipients)
    {
        foreach (var r in recipients)
        {
            var addresses = r.Addresses.Count == 0 ? new List<PostalAddress> { new() } : r.Addresses;
            foreach (var a in addresses)
            {
                yield return new[]
                {
                    r.Name, r.Department, r.ContactName, RecipientCategoryNames.Display(r.Category), r.IsFavorite ? "igen" : "", a.Label,
                    a.PostalCode, a.City, a.District, a.StreetName, a.StreetType, a.HouseNumber, a.BuildingDetail, a.ParcelNumber, a.PoBox,
                    a.Country, r.Email, r.Phone, r.Note,
                };
            }
        }
    }

    public static void Export(string path, IEnumerable<Recipient> recipients)
    {
        var rows = ExportRows(recipients).ToList();
        if (path.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase)) XlsxIo.Write(path, "Címjegyzék", ExportHeaders, rows);
        else CsvReader.Write(path, ExportHeaders, rows);
    }
}

/// <summary>vCard (2.1/3.0/4.0) olvasó: N, FN, ORG, ADR, EMAIL, TEL, NOTE.</summary>
public static class VCardReader
{
    public static List<Recipient> Read(string path)
    {
        var bytes = File.ReadAllBytes(path);
        return Parse(CsvReader.Decode(bytes));
    }

    public static List<Recipient> Parse(string text)
    {
        var list = new List<Recipient>();
        // Folytatósorok összevonása (RFC 6350 3.2).
        var unfolded = new List<string>();
        foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
        {
            if ((raw.StartsWith(' ') || raw.StartsWith('\t')) && unfolded.Count > 0) unfolded[^1] += raw[1..];
            else unfolded.Add(raw);
        }
        Recipient? cur = null;
        string fn = "", org = "";
        foreach (var line in unfolded)
        {
            var idx = line.IndexOf(':');
            if (idx < 0) continue;
            var key = line[..idx];
            var value = line[(idx + 1)..];
            var name = key.Split(';')[0].ToUpperInvariant();
            if (name.Contains('.')) name = name[(name.IndexOf('.') + 1)..];
            if (key.Contains("QUOTED-PRINTABLE", StringComparison.OrdinalIgnoreCase)) value = DecodeQp(value, key);
            switch (name)
            {
                case "BEGIN": cur = new Recipient(); fn = ""; org = ""; break;
                case "END":
                    if (cur != null)
                    {
                        if (!string.IsNullOrWhiteSpace(org)) { cur.Name = org; if (!string.IsNullOrWhiteSpace(fn)) cur.ContactName = fn; }
                        else cur.Name = fn;
                        if (cur.Name.Length > 0) list.Add(cur);
                    }
                    cur = null;
                    break;
                case "FN": fn = Unescape(value); break;
                case "N" when string.IsNullOrEmpty(fn):
                {
                    var p = value.Split(';');
                    fn = string.Join(" ", new[] { p.ElementAtOrDefault(3), p.ElementAtOrDefault(0), p.ElementAtOrDefault(1) }
                        .Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => Unescape(s!)));
                    break;
                }
                case "ORG":
                {
                    var p = value.Split(';');
                    org = Unescape(p[0]);
                    if (cur != null && p.Length > 1) cur.Department = Unescape(p[1]);
                    break;
                }
                case "ADR" when cur != null:
                {
                    // PO box; extended; street; locality; region; postal code; country
                    var p = value.Split(';').Select(Unescape).ToArray();
                    var a = new PostalAddress
                    {
                        PoBox = p.ElementAtOrDefault(0) ?? "",
                        BuildingDetail = p.ElementAtOrDefault(1) ?? "",
                        City = p.ElementAtOrDefault(3) ?? "",
                        PostalCode = p.ElementAtOrDefault(5) ?? "",
                        Country = CountryNames.IsHungary(p.ElementAtOrDefault(6)) ? "" : p.ElementAtOrDefault(6) ?? "",
                        Label = key.Contains("WORK", StringComparison.OrdinalIgnoreCase) ? "Munkahelyi" : key.Contains("HOME", StringComparison.OrdinalIgnoreCase) ? "Otthoni" : "",
                    };
                    var street = p.ElementAtOrDefault(2) ?? "";
                    var parsed = AddressParser.Parse("X\n" + street);
                    if (!string.IsNullOrEmpty(parsed.Address.StreetName))
                    {
                        a.StreetName = parsed.Address.StreetName; a.StreetType = parsed.Address.StreetType; a.HouseNumber = parsed.Address.HouseNumber;
                        if (a.BuildingDetail.Length == 0) a.BuildingDetail = parsed.Address.BuildingDetail;
                    }
                    else if (a.IsDomestic) a.StreetName = street;
                    else a.ForeignStreetLine = street;
                    cur.Addresses.Add(a);
                    break;
                }
                case "EMAIL" when cur != null && cur.Email.Length == 0: cur.Email = value.Trim(); break;
                case "TEL" when cur != null && cur.Phone.Length == 0: cur.Phone = value.Trim(); break;
                case "NOTE" when cur != null: cur.Note = Unescape(value); break;
            }
        }
        return list;
    }

    private static string Unescape(string s) => s.Replace("\\n", "\n").Replace("\\N", "\n").Replace("\\,", ",").Replace("\\;", ";").Replace("\\\\", "\\").Trim();

    private static string DecodeQp(string value, string key)
    {
        var bytes = new List<byte>();
        for (var i = 0; i < value.Length; i++)
        {
            if (value[i] == '=' && i + 2 < value.Length && Uri.IsHexDigit(value[i + 1]) && Uri.IsHexDigit(value[i + 2]))
            {
                bytes.Add(System.Convert.ToByte(value.Substring(i + 1, 2), 16));
                i += 2;
            }
            else bytes.Add((byte)value[i]);
        }
        var enc = key.Contains("CHARSET=UTF-8", StringComparison.OrdinalIgnoreCase) ? Encoding.UTF8 : CodePagesHelper.Win1250;
        return enc.GetString(bytes.ToArray());
    }
}

public static class CodePagesHelper
{
    static CodePagesHelper() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    public static Encoding Win1250 => Encoding.GetEncoding(1250);
}
