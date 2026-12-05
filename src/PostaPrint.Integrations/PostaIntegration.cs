using System.Globalization;
using System.Text;
using System.Xml;
using PdfSharp.Pdf;
using PdfSharp.Pdf.Content;
using PdfSharp.Pdf.Content.Objects;
using PdfSharp.Pdf.IO;
using PostaPrint.Core.Model;
using PostaPrint.Core.Text;

namespace PostaPrint.Integrations;

/// <summary>A Magyar Posta hivatalos oldalai (dokumentált URL-ek; nincs nem dokumentált API-hívás).</summary>
public static class PostaLinks
{
    public const string EPostakonyv = "https://www.posta.hu/epostakonyv";
    public const string EPostakonyvHelp = "https://www.posta.hu/sugo_web_efj";
    public const string EfjBusinessPage = "https://www.posta.hu/uzleti_partnerek/elektronikus_feladojegyzek";
    public const string Forms = "https://www.posta.hu/ugyfelszolgalat/nyomtatvanyok_urlapok";
    public const string ReturnReceipt = "https://www.posta.hu/level/kulonszolgatatasok/tertiveveny";
    public const string Addressing = "https://www.posta.hu/ugyfelszolgalat/helyes_cimzes";
    public const string AddressingPdf = "https://www.posta.hu/static/internet/download/HU_Helyes_cimzes_2024_08.pdf";
    public const string PostalCodes = "https://www.posta.hu/ugyfelszolgalat/iranyitoszam_kereso";
    public static string Tracking(string number) => TrackingNumbers.TrackingUrl(number);
}

/// <summary>Hivatalos küldeményazonosítók importálása szövegből, CSV/XLSX-ből vagy PDF-ből (ePostakönyv).</summary>
public static class TrackingIdImporter
{
    public static IReadOnlyList<string> FromText(string text) => TrackingNumbers.ExtractAll(text);

    public static IReadOnlyList<string> FromFile(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        return ext switch
        {
            ".pdf" => FromText(PdfTextExtractor.ExtractText(path) + "\n" + Path.GetFileNameWithoutExtension(path)),
            ".xlsx" or ".xlsm" or ".csv" or ".tsv" => FromText(string.Join("\n", XlsxIo.ReadAny(path, hasHeader: false).Rows.Select(r => string.Join(" ", r)))),
            _ => FromText(CsvReader.Decode(File.ReadAllBytes(path))),
        };
    }
}

/// <summary>
/// Egyszerű PDF-szövegkinyerés (PDFsharp tartalomfolyam-olvasóval). Csak az egyszerű kódolású
/// szövegeket olvassa (WinAnsi/Standard); beágyazott CID-betűkészleteknél üres lehet. Csak azonosítók
/// felismerésére szolgál, a felhasználó a találatokat jóváhagyja.
/// </summary>
public static class PdfTextExtractor
{
    public static string ExtractText(string path)
    {
        var sb = new StringBuilder();
        try
        {
            using var doc = PdfReader.Open(path, PdfDocumentOpenMode.Import);
            foreach (var page in doc.Pages)
            {
                var content = ContentReader.ReadContent(page);
                Walk(content, sb);
                sb.AppendLine();
            }
        }
        catch (Exception ex) when (ex is PdfReaderException or InvalidOperationException or NotImplementedException or IndexOutOfRangeException or InvalidCastException)
        {
            // Nem olvasható tartalom: a hívó a fájlnévből is próbálkozik.
        }
        return sb.ToString();
    }

    private static void Walk(CObject obj, StringBuilder sb)
    {
        switch (obj)
        {
            case CArray arr:
                foreach (var o in arr) Walk(o, sb);
                break;
            case CSequence seq:
                foreach (var o in seq) Walk(o, sb);
                break;
            case COperator op when op.OpCode.Name is "Tj" or "TJ" or "'" or "\"":
                foreach (var o in op.Operands) Walk(o, sb);
                sb.Append(' ');
                break;
            case CString s:
                sb.Append(s.Value);
                break;
        }
    }
}

/// <summary>Kézbesítési igazolás (PDF) hozzárendelése küldeményhez: azonosító a fájlnévben vagy a szövegben.</summary>
public static class ProofOfDeliveryMatcher
{
    public static string? FindTrackingNumber(string pdfPath)
    {
        var fromName = TrackingNumbers.ExtractAll(Path.GetFileNameWithoutExtension(pdfPath).Replace('_', ' '));
        if (fromName.Count > 0) return fromName[0];
        var fromText = TrackingNumbers.ExtractAll(PdfTextExtractor.ExtractText(pdfPath));
        return fromText.FirstOrDefault();
    }
}

/// <summary>
/// Magyar irányítószám-adatbázis importja. A Magyar Posta „Iranyitoszam-Internet” munkafüzetét teljes
/// egészében feldolgozza: a „Települések” lap mellett a nagyvárosok (Budapest, Miskolc, Debrecen, Szeged,
/// Pécs, Győr) utcajegyzék-lapjait is, mert ezek irányítószámai csak ott szerepelnek. Más, egyszerű
/// táblázat (irányítószám + település [+ településrész]) is importálható.
/// </summary>
public static class PostalCodeImporter
{
    /// <summary>Utcajegyzék-lap neve → település (a Posta munkafüzetének elnevezése szerint).</summary>
    public static string? CityOfStreetSheet(string sheetName)
    {
        var n = sheetName.Trim();
        if (n.Equals("Bp.u.", StringComparison.OrdinalIgnoreCase) || n.StartsWith("Bp.", StringComparison.OrdinalIgnoreCase)) return "Budapest";
        return n.EndsWith(" u.", StringComparison.Ordinal) ? n[..^3].Trim() : null;
    }

    public static List<(string Code, string City, string Part)> Read(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext is ".xlsx" or ".xlsm")
        {
            var sheets = XlsxIo.SheetNames(path);
            if (sheets.Count > 1 && sheets.Any(s => CityOfStreetSheet(s) != null))
            {
                var all = new List<(string, string, string)>();
                foreach (var sheet in sheets)
                {
                    var city = CityOfStreetSheet(sheet);
                    if (city != null) all.AddRange(ReadStreetSheet(XlsxIo.Read(path, sheet), city));
                    else if (TextNormalizer.SearchKey(sheet).StartsWith("telepules", StringComparison.Ordinal)) all.AddRange(ReadTable(XlsxIo.Read(path, sheet)));
                }
                return all.Distinct().ToList();
            }
        }
        return ReadTable(XlsxIo.ReadAny(path)).Distinct().ToList();
    }

    /// <summary>
    /// A Posta munkafüzetének utcajegyzék-lapjai (Budapest és a nagyvárosok): irányítószám, település,
    /// közterület neve és jellege. Más táblázatnál üres lista.
    /// </summary>
    public static List<(string Code, string City, string Name, string Type)> ReadStreets(string path)
    {
        var list = new List<(string, string, string, string)>();
        if (Path.GetExtension(path).ToLowerInvariant() is not (".xlsx" or ".xlsm")) return list;
        foreach (var sheet in XlsxIo.SheetNames(path))
        {
            if (CityOfStreetSheet(sheet) is not { } city) continue;
            var t = XlsxIo.Read(path, sheet);
            var codeCol = Find(t, "irsz", "iranyitoszam");
            var nameCol = Find(t, "utcanev", "cimhely", "kozterulet neve", "nev");
            var typeCol = Find(t, "utotag", "jelleg", "tipus");
            if (codeCol < 0) codeCol = 0;
            if (nameCol < 0) nameCol = 1;
            if (typeCol < 0) typeCol = 2;
            for (var r = 0; r < t.Rows.Count; r++)
            {
                var code = Code(t.Cell(r, codeCol));
                var name = TextNormalizer.CleanLine(t.Cell(r, nameCol));
                if (code.Length != 4 || name.Length == 0) continue;
                list.Add((code, city, name, StreetTypes.Normalize(TextNormalizer.CleanLine(t.Cell(r, typeCol)))));
            }
        }
        return list.Distinct().ToList();
    }

    private static int Find(TabularData t, params string[] keys)
    {
        for (var i = 0; i < t.Headers.Count; i++)
        {
            var h = TextNormalizer.SearchKey(t.Headers[i]);
            if (keys.Any(k => h == k || h.StartsWith(k, StringComparison.Ordinal))) return i;
        }
        return -1;
    }

    private static string Code(string s) => new(s.Where(char.IsDigit).ToArray());

    /// <summary>Egyszerű tábla: irányítószám, település, (településrész).</summary>
    public static List<(string Code, string City, string Part)> ReadTable(TabularData t)
    {
        var codeCol = Find(t, "iranyitoszam", "irsz", "irszam", "zip");
        var partCol = Find(t, "telepulesresz", "kerulet", "resz");
        var cityCol = -1;
        for (var i = 0; i < t.Headers.Count && cityCol < 0; i++)
        {
            var h = TextNormalizer.SearchKey(t.Headers[i]);
            if (i != partCol && (h.StartsWith("telepules", StringComparison.Ordinal) || h.StartsWith("helyseg", StringComparison.Ordinal) || h.StartsWith("varos", StringComparison.Ordinal) || h == "city")) cityCol = i;
        }
        if (codeCol < 0 || cityCol < 0) { codeCol = 0; cityCol = 1; } // fejléc nélküli tábla: első két oszlop
        var list = new List<(string, string, string)>();
        for (var r = 0; r < t.Rows.Count; r++)
        {
            var code = Code(t.Cell(r, codeCol));
            var city = t.Cell(r, cityCol).Trim();
            if (code.Length != 4 || city.Length == 0) continue;
            list.Add((code, city, partCol >= 0 ? t.Cell(r, partCol).Trim() : ""));
        }
        return list;
    }

    /// <summary>Nagyvárosi utcajegyzék: minden irányítószám a városhoz tartozik; Budapestnél a kerület a településrész.</summary>
    public static List<(string Code, string City, string Part)> ReadStreetSheet(TabularData t, string city)
    {
        var codeCol = Find(t, "irsz", "iranyitoszam");
        if (codeCol < 0) codeCol = 0;
        var districtCol = Find(t, "ker");
        var list = new List<(string, string, string)>();
        for (var r = 0; r < t.Rows.Count; r++)
        {
            var code = Code(t.Cell(r, codeCol));
            if (code.Length != 4) continue;
            var district = districtCol >= 0 ? t.Cell(r, districtCol).Trim() : "";
            list.Add((code, city, district.Length > 0 ? $"{district} kerület" : ""));
        }
        return list;
    }
}

/// <summary>
/// Elektronikus feladójegyzék (EFJ) XML-export – KÍSÉRLETI, alapértelmezésben letiltva.
/// Szerkezete a Magyar Posta „Elektronikus Feladójegyzék I. – Levélküldemények” XSD-jét (level_ver8.16.xsd)
/// követi: elemsorrend, kötelező elemek (efj_zaras, felado_vevokod, felado_megallapodas, suly,
/// tv_vonalkod, tv_vonalkod_tipus), a különszolgáltatások vesszővel elválasztott listája.
/// A specifikáció a Posta tulajdona; használatához a Posta hozzájárulása és első beküldés előtt
/// mintafájl-jóváhagyás szükséges. Az exportált fájlt az ePostakönyv importjával ellenőrizni kell.
/// </summary>
public static class EfjExporter
{
    public sealed class EfjHeader
    {
        /// <summary>Vevőkód (10 számjegy, a Postával kötött szerződésből).</summary>
        public string CustomerCode { get; set; } = "";
        /// <summary>Megállapodás-azonosító (8 számjegy).</summary>
        public string ContractCode { get; set; } = "";
        public string SenderName { get; set; } = "";
        public string SenderPostalCode { get; set; } = "";
        public string SenderCity { get; set; } = "";
        public string SenderAddress { get; set; } = "";
        public string SenderEmail { get; set; } = "";
        public string SenderPhone { get; set; } = "";
        public string SoftwareName { get; set; } = "PostaPrint";
        /// <summary>
        /// Tértivevény visszaküldési módja (tv_mod, XSD st_tv_mod): 1 = papír, 2 = FTP, 3 = e-mailben link,
        /// 4 = Hivatali Kapu, 5 = posta.hu. A szerződéstől függ, ezért a felhasználó választja; nincs alapérték.
        /// </summary>
        public string ReturnReceiptMode { get; set; } = "";
    }

    /// <summary>Hivatalos irat értesítő típusai az XSD (st_hiv_ertesito) szerint, pont nélküli alakban.</summary>
    public static readonly IReadOnlyList<string> OfficialNoticeTypes = new[]
    {
        "A/1", "A/1/SK", "A/2", "A/3", "A/4", "A/5", "A/6", "A/7", "A/7/2", "A/8", "A/9", "A/10", "A/10/SK",
    };

    public static readonly IReadOnlyDictionary<string, string> ReturnReceiptModes = new Dictionary<string, string>
    {
        ["1"] = "Papír tértivevény",
        ["2"] = "FTP-szerver",
        ["3"] = "E-mailben küldött link",
        ["4"] = "Hivatali Kapu",
        ["5"] = "posta.hu",
    };

    public sealed record EfjProblem(string InternalId, string Message);

    /// <summary>Különszolgáltatás-kódok (EFJ XSD): K_AJN ajánlott, K_TEV tértivevény, K_SKZ saját kézbe, K_ENY értéknyilvánítás.</summary>
    public static IEnumerable<string> ServiceCodes(PostalServices s)
    {
        if (s.HasFlag(PostalServices.Registered)) yield return "K_AJN";
        if (s.HasFlag(PostalServices.ReturnReceipt)) yield return "K_TEV";
        if (s.HasFlag(PostalServices.PersonalDelivery)) yield return "K_SKZ";
        if (s.HasFlag(PostalServices.InsuredValue)) yield return "K_ENY";
    }

    public static string BaseService(Shipment s) => s.Kind == ShipmentKind.OfficialDocument ? "A_15_HIV" : "A_111_LEV";

    /// <summary>Az XSD formai szabályainak ellenőrzése exportálás előtt. Hibás tételnél nem exportál.</summary>
    public static List<EfjProblem> Validate(EfjHeader h, IReadOnlyList<Shipment> shipments)
    {
        var p = new List<EfjProblem>();
        if (!IsDigits(h.CustomerCode, 10)) p.Add(new("", "A vevőkód 10 számjegyből áll (felado_vevokod)."));
        if (!IsDigits(h.ContractCode, 8)) p.Add(new("", "A megállapodás-azonosító 8 számjegyből áll (felado_megallapodas)."));
        if (string.IsNullOrWhiteSpace(h.SenderName)) p.Add(new("", "Hiányzik a feladó neve."));
        if (!IsDigits(h.SenderPostalCode, 4)) p.Add(new("", "A feladó irányítószáma 4 számjegy."));
        if (h.SenderCity.Trim().Length < 2) p.Add(new("", "Hiányzik a feladó települése."));
        if (shipments.Any(s => s.Services.HasFlag(PostalServices.ReturnReceipt)) && !ReturnReceiptModes.ContainsKey(h.ReturnReceiptMode))
            p.Add(new("", "Tértivevényes tételekhez válassza ki a tértivevény visszaküldési módját (tv_mod)."));
        foreach (var s in shipments)
        {
            var a = s.Recipient.Address;
            if (!a.IsDomestic) { p.Add(new(s.InternalId, "Az EFJ-export csak belföldi tételeket kezel.")); continue; }
            if (!ServiceRules.IsBooked(s.Kind)) { p.Add(new(s.InternalId, "Csak nyilvántartott (ajánlott/hivatalos) küldemény kerülhet a jegyzékbe.")); continue; }
            if (s.WeightGrams > 99999) p.Add(new(s.InternalId, "A tömeg legfeljebb 5 számjegyű lehet."));
            if (s.Services.HasFlag(PostalServices.InsuredValue) && s.InsuredAmount is not > 0) p.Add(new(s.InternalId, "Értéknyilvánításhoz meg kell adni az összeget."));
            if (s.Kind == ShipmentKind.OfficialDocument && s.OfficialNoticeType.Trim().Length > 0 && !OfficialNoticeTypes.Contains(s.OfficialNoticeType.Trim().TrimEnd('.')))
                p.Add(new(s.InternalId, $"Ismeretlen hivatalos irat értesítő: {s.OfficialNoticeType}."));
            var id = TrackingNumbers.Normalize(s.TrackingNumber);
            if (!System.Text.RegularExpressions.Regex.IsMatch(id, "^[A-Z]{2}[0-9]{14}$"))
                p.Add(new(s.InternalId, "Hiányzó vagy érvénytelen belföldi küldeményazonosító."));
            if (s.WeightGrams is not > 0) p.Add(new(s.InternalId, "Hiányzik a tömeg (gramm)."));
            if (string.IsNullOrWhiteSpace(s.Recipient.Name)) p.Add(new(s.InternalId, "Hiányzik a címzett neve."));
            if (!IsDigits(a.PostalCode, 4)) p.Add(new(s.InternalId, "A címzett irányítószáma 4 számjegy."));
            if (a.City.Trim().Length < 2) p.Add(new(s.InternalId, "Hiányzik a címzett települése."));
        }
        return p;
    }

    public static void Export(string path, EfjHeader header, IReadOnlyList<Shipment> shipments, DateTime? closedAt = null)
    {
        var problems = Validate(header, shipments);
        if (problems.Count > 0)
            throw new InvalidOperationException("Az EFJ-export nem készíthető el:\n" + string.Join("\n", problems.Select(x => (x.InternalId.Length > 0 ? x.InternalId + ": " : "") + x.Message)));

        var settings = new XmlWriterSettings { Encoding = CodePagesHelper.Win1250, Indent = true };
        using var w = XmlWriter.Create(path, settings);
        w.WriteStartDocument();
        w.WriteComment(" PostaPrint – KÍSÉRLETI EFJ-export. Beküldés előtt ellenőrizze az ePostakönyvben. ");
        w.WriteStartElement("jegyzek_adatok");

        w.WriteStartElement("efj_adatok");
        w.WriteElementString("efj_zaras", (closedAt ?? DateTime.Now).ToString("yyMMdd_HHmmss", CultureInfo.InvariantCulture));
        w.WriteElementString("efj_szoftver", Trunc(header.SoftwareName, 50));
        w.WriteEndElement();

        w.WriteStartElement("jegyzek_adat");
        w.WriteStartElement("ugyfel_adatok");
        w.WriteElementString("felado_vevokod", header.CustomerCode);
        w.WriteElementString("felado_megallapodas", header.ContractCode);
        w.WriteElementString("felado_nev", Trunc(header.SenderName, 150));
        w.WriteElementString("felado_irsz", header.SenderPostalCode);
        w.WriteElementString("felado_hely", Trunc(header.SenderCity, 35));
        Opt(w, "felado_kozelebbi_cim", Trunc(header.SenderAddress, 60));
        // Az XSD mintájának nem megfelelő e-mail/telefon kimarad (nem kötelező mezők).
        if (EmailPattern.IsMatch(header.SenderEmail.Trim()) && header.SenderEmail.Trim().Length <= 60) Opt(w, "felado_email", header.SenderEmail);
        if (PhonePattern.IsMatch(header.SenderPhone.Trim())) Opt(w, "felado_telefon", header.SenderPhone);
        w.WriteEndElement();

        w.WriteStartElement("tomeges_adatok");
        w.WriteStartElement("belf_tetelek");
        w.WriteStartElement("nyilvantartott_tetelek");
        var n = 1;
        foreach (var s in shipments)
        {
            var a = s.Recipient.Address;
            w.WriteStartElement("nyilvantartott_tetel");
            w.WriteElementString("sorszam", n++.ToString(CultureInfo.InvariantCulture));
            w.WriteElementString("azonosito", TrackingNumbers.Normalize(s.TrackingNumber));
            w.WriteElementString("alapszolg", BaseService(s));
            w.WriteElementString("suly", s.WeightGrams!.Value.ToString(CultureInfo.InvariantCulture));
            var codes = string.Join(",", ServiceCodes(s.Services));
            Opt(w, "kulonszolgok", codes);
            if (s.Services.HasFlag(PostalServices.InsuredValue) && s.InsuredAmount is > 0)
                w.WriteElementString("eny_osszeg", decimal.Round(s.InsuredAmount.Value).ToString(CultureInfo.InvariantCulture));
            w.WriteElementString("cimzett_nev", Trunc(string.Join(" ", new[] { s.Recipient.Name, s.Recipient.Department }.Where(x => !string.IsNullOrWhiteSpace(x))), 150));
            w.WriteElementString("cimzett_irsz", a.PostalCode);
            w.WriteElementString("cimzett_hely", Trunc(a.City, 35));
            if (!string.IsNullOrWhiteSpace(a.PoBox))
                w.WriteElementString("cimzett_postafiok", Trunc(a.PoBox, 10));
            else
            {
                Opt(w, "cimzett_kozterulet_nev", Trunc(a.StreetName, 80));
                Opt(w, "cimzett_kozterulet_jelleg", Trunc(a.StreetType, 80));
                Opt(w, "cimzett_hazszam", Trunc(a.HouseNumber, 30));
            }
            var own = string.IsNullOrWhiteSpace(s.InternalReference) ? s.FileNumber : s.InternalReference;
            Opt(w, "sajat_azonosito", Trunc(own, 50));
            if (s.Services.HasFlag(PostalServices.ReturnReceipt))
                w.WriteElementString("tv_mod", header.ReturnReceiptMode);
            // Az XSD szerint kötelező elemek, saját tértivevény-vonalkód hiányában üresen.
            w.WriteElementString("tv_vonalkod", "");
            w.WriteElementString("tv_vonalkod_tipus", "");
            if (s.Kind == ShipmentKind.OfficialDocument && !string.IsNullOrWhiteSpace(s.OfficialNoticeType))
                w.WriteElementString("hiv_ertesito", s.OfficialNoticeType.Trim());
            w.WriteEndElement();
        }
        w.WriteEndElement(); // nyilvantartott_tetelek
        w.WriteEndElement(); // belf_tetelek
        w.WriteEndElement(); // tomeges_adatok
        w.WriteEndElement(); // jegyzek_adat
        w.WriteEndElement(); // jegyzek_adatok
        w.WriteEndDocument();
    }

    private static readonly System.Text.RegularExpressions.Regex EmailPattern = new(@"^([a-zA-Z0-9]+)([\._\-]([a-zA-Z0-9]+))*[@]([a-zA-Z0-9]+)([\._\-]([a-zA-Z0-9]+))*[\.]([a-zA-Z0-9]){2,}$");
    private static readonly System.Text.RegularExpressions.Regex PhonePattern = new(@"^[+]36((1-[0-9]{7})|([2-9][0-9]{1}-[0-9]{6,7}))$");
    private static bool IsDigits(string? s, int len) => s != null && s.Length == len && s.All(char.IsAsciiDigit);
    private static void Opt(XmlWriter w, string name, string value) { if (!string.IsNullOrWhiteSpace(value)) w.WriteElementString(name, value.Trim()); }
    private static string Trunc(string? s, int max) => (s ?? "").Length <= max ? s ?? "" : s![..max];
}

/// <summary>Feladójegyzék (belső lista) CSV/XLSX-ben: a tömegesen előkészített küldemények áttekintése.</summary>
public static class PostingListExporter
{
    public static readonly string[] Headers =
    {
        "Sorszám", "Belső azonosító", "Küldeményazonosító", "Címzett", "Irányítószám", "Település", "Cím", "Küldemény típusa",
        "Szolgáltatások", "Boríték", "Projekt", "Iktatószám", "Állapot",
    };

    public static void Export(string path, IReadOnlyList<Shipment> shipments)
    {
        var rows = shipments.Select((s, i) => (IReadOnlyList<string>)new[]
        {
            (i + 1).ToString(CultureInfo.InvariantCulture), s.InternalId, TrackingNumbers.Format(s.TrackingNumber), s.Recipient.Name,
            s.Recipient.Address.PostalCode, s.Recipient.Address.City, AddressFormatter.StreetLine(s.Recipient.Address),
            ShipmentNames.Display(s.Kind), ShipmentNames.Display(s.Services), s.EnvelopeCode, s.ProjectName, s.FileNumber,
            ShipmentNames.Display(s.Status),
        }).ToList();
        if (path.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase)) XlsxIo.Write(path, "Feladójegyzék", Headers, rows);
        else CsvReader.Write(path, Headers, rows);
    }
}
