namespace PostaPrint.Core.Model;

/// <summary>Strukturált postai cím. Belföldi és külföldi címekhez egyaránt.</summary>
public sealed class PostalAddress
{
    public long Id { get; set; }
    /// <summary>Cím megnevezése (pl. „Székhely”, „Ügyfélszolgálat”), ha egy szervezetnek több címe van.</summary>
    public string Label { get; set; } = "";
    public string PostalCode { get; set; } = "";
    public string City { get; set; } = "";
    /// <summary>Budapesti kerület vagy településrész (opcionális, a település után kerül).</summary>
    public string District { get; set; } = "";
    public string StreetName { get; set; } = "";
    /// <summary>Közterület jellege (utca, út, tér, köz …).</summary>
    public string StreetType { get; set; } = "";
    public string HouseNumber { get; set; } = "";
    /// <summary>Épület, lépcsőház, emelet, ajtó.</summary>
    public string BuildingDetail { get; set; } = "";
    /// <summary>Helyrajzi szám (közterületi cím helyett).</summary>
    public string ParcelNumber { get; set; } = "";
    /// <summary>Postafiók száma (pl. „123”).</summary>
    public string PoBox { get; set; } = "";
    /// <summary>Ország; üres vagy „Magyarország” = belföld.</summary>
    public string Country { get; set; } = "";
    /// <summary>Külföldi cím szabad sora (utca, házszám) – külföldi címeknél.</summary>
    public string ForeignStreetLine { get; set; } = "";

    public bool IsDomestic => string.IsNullOrWhiteSpace(Country) || CountryNames.IsHungary(Country);

    public bool IsEmpty =>
        string.IsNullOrWhiteSpace(PostalCode) && string.IsNullOrWhiteSpace(City) &&
        string.IsNullOrWhiteSpace(StreetName) && string.IsNullOrWhiteSpace(PoBox) &&
        string.IsNullOrWhiteSpace(ParcelNumber) && string.IsNullOrWhiteSpace(ForeignStreetLine);

    public PostalAddress Clone() => (PostalAddress)MemberwiseClone();

    /// <summary>Egysoros összefoglaló (keresés, listák).</summary>
    public string OneLine() => string.Join(", ",
        new[] { PostalCode + " " + City, AddressFormatter.StreetLine(this), Country }
            .Select(s => s.Trim()).Where(s => s.Length > 0));
}

public static class CountryNames
{
    public static bool IsHungary(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return true;
        var n = Text.TextNormalizer.SearchKey(s);
        return n is "magyarorszag" or "hungary" or "hu" or "hun" or "magyarorszag hungary";
    }
}
