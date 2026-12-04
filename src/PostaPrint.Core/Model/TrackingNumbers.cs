using System.Text.RegularExpressions;

namespace PostaPrint.Core.Model;

public enum TrackingFormat
{
    Unknown,
    /// <summary>Belföldi, 16 karakter: 2 betű + 4 jegyű irányítószám + 9 jegyű sorszám + ellenőrző (mod 10, súlyok 3,1,…).</summary>
    Domestic16,
    /// <summary>Nemzetközi UPU S10: 2 betű + 8 jegy + ellenőrző (mod 11) + 2 betűs országkód.</summary>
    UpuS10,
}

public sealed record TrackingAnalysis(string Normalized, TrackingFormat Format, bool IsValid, string Message)
{
    public string Prefix => Normalized.Length >= 2 ? Normalized[..2] : "";
    public bool IsDomesticRegistered => Format == TrackingFormat.Domestic16 && Prefix == "RL";
    public bool IsInternationalRegistered => Format == TrackingFormat.UpuS10 && Prefix == "RR";
}

/// <summary>
/// Postai küldeményazonosítók <b>ellenőrzése</b>. A program soha nem generál azonosítót:
/// csak a Magyar Postától szabályosan beszerzett azonosítók használhatók.
/// Forrás: EFJ műszaki specifikáció (v8.15) 48–52. o.; UPU S10.
/// </summary>
public static partial class TrackingNumbers
{
    [GeneratedRegex(@"^(?<p>[A-Z]{2})(?<irsz>\d{4})(?<ser>\d{9})(?<cd>\d)$")]
    private static partial Regex Domestic();

    [GeneratedRegex(@"^(?<p>[A-Z]{2})(?<ser>\d{8})(?<cd>\d)(?<cc>[A-Z]{2})$")]
    private static partial Regex S10();

    public const string TrackingUrlTemplate = "https://www.posta.hu/nyomkovetes/nyitooldal?searchvalue={0}";

    public static string Normalize(string? s) =>
        new string((s ?? "").Where(c => !char.IsWhiteSpace(c) && c != '-').ToArray()).ToUpperInvariant();

    public static int DomesticCheckDigit(string serial9)
    {
        if (serial9.Length != 9 || !serial9.All(char.IsDigit)) throw new ArgumentException("9 jegyű sorszám szükséges.");
        var sum = 0;
        for (var i = 0; i < 9; i++) sum += (serial9[i] - '0') * (i % 2 == 0 ? 3 : 1);
        return sum % 10;
    }

    public static int S10CheckDigit(string serial8)
    {
        if (serial8.Length != 8 || !serial8.All(char.IsDigit)) throw new ArgumentException("8 jegyű sorszám szükséges.");
        int[] w = { 8, 6, 4, 2, 3, 5, 9, 7 };
        var sum = 0;
        for (var i = 0; i < 8; i++) sum += (serial8[i] - '0') * w[i];
        var cd = 11 - sum % 11;
        return cd switch { 10 => 0, 11 => 5, _ => cd };
    }

    public static TrackingAnalysis Analyze(string? input)
    {
        var n = Normalize(input);
        if (n.Length == 0) return new(n, TrackingFormat.Unknown, false, "Üres azonosító.");
        var m = Domestic().Match(n);
        if (m.Success)
        {
            var cd = DomesticCheckDigit(m.Groups["ser"].Value);
            return cd == m.Groups["cd"].Value[0] - '0'
                ? new(n, TrackingFormat.Domestic16, true, "Belföldi azonosító, ellenőrző számjegy rendben.")
                : new(n, TrackingFormat.Domestic16, false, $"Hibás ellenőrző számjegy (várt: {cd}).");
        }
        m = S10().Match(n);
        if (m.Success)
        {
            var cd = S10CheckDigit(m.Groups["ser"].Value);
            return cd == m.Groups["cd"].Value[0] - '0'
                ? new(n, TrackingFormat.UpuS10, true, "Nemzetközi (UPU S10) azonosító, ellenőrző számjegy rendben.")
                : new(n, TrackingFormat.UpuS10, false, $"Hibás ellenőrző számjegy (várt: {cd}).");
        }
        return new(n, TrackingFormat.Unknown, false, "Ismeretlen formátum (belföldi: 2 betű + 14 számjegy; nemzetközi: 2 betű + 9 számjegy + 2 betű).");
    }

    /// <summary>Olvasható tagolás: „RL 7201 123456789 5” vagy „RR 12345678 9 HU”.</summary>
    public static string Format(string? input)
    {
        var a = Analyze(input);
        var n = a.Normalized;
        return a.Format switch
        {
            TrackingFormat.Domestic16 => $"{n[..2]} {n[2..6]} {n[6..15]} {n[15]}",
            TrackingFormat.UpuS10 => $"{n[..2]} {n[2..10]} {n[10]} {n[11..]}",
            _ => n,
        };
    }

    public static string TrackingUrl(string trackingNumber) =>
        string.Format(System.Globalization.CultureInfo.InvariantCulture, TrackingUrlTemplate, Uri.EscapeDataString(Normalize(trackingNumber)));

    /// <summary>Azonosítók kinyerése szabad szövegből (pl. ePostakönyv PDF-ből vagy CSV-ből).</summary>
    public static IReadOnlyList<string> ExtractAll(string text)
    {
        var found = new List<string>();
        foreach (Match m in CandidateRx().Matches((text ?? "").ToUpperInvariant()))
        {
            var a = Analyze(m.Value);
            if (a.IsValid && !found.Contains(a.Normalized)) found.Add(a.Normalized);
        }
        return found;
    }

    [GeneratedRegex(@"\b[A-Z]{2}[\s\-]?\d{4}[\s\-]?\d{9}[\s\-]?\d\b|\b[A-Z]{2}[\s\-]?\d{8}[\s\-]?\d[\s\-]?[A-Z]{2}\b")]
    private static partial Regex CandidateRx();
}
