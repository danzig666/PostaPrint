namespace PostaPrint.Core.Model;

public enum RecipientCategory
{
    Egyeb = 0,
    Onkormanyzat,
    PolgarmesteriHivatal,
    Kormanyhivatal,
    AllamiFoepitesz,
    Hatosag,
    Tervezoiroda,
    Megrendelo,
    Maganszemely,
    EgyebPartner,
}

public static class RecipientCategoryNames
{
    public static string Display(RecipientCategory c) => c switch
    {
        RecipientCategory.Onkormanyzat => "Önkormányzatok",
        RecipientCategory.PolgarmesteriHivatal => "Polgármesteri hivatalok",
        RecipientCategory.Kormanyhivatal => "Kormányhivatalok",
        RecipientCategory.AllamiFoepitesz => "Állami főépítészek",
        RecipientCategory.Hatosag => "Hatóságok",
        RecipientCategory.Tervezoiroda => "Tervezőirodák",
        RecipientCategory.Megrendelo => "Megrendelők",
        RecipientCategory.Maganszemely => "Magánszemélyek",
        RecipientCategory.EgyebPartner => "Egyéb partnerek",
        _ => "Nincs kategória",
    };

    public static RecipientCategory Parse(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return RecipientCategory.Egyeb;
        var k = Text.TextNormalizer.SearchKey(s);
        foreach (var c in Enum.GetValues<RecipientCategory>())
        {
            var d = Text.TextNormalizer.SearchKey(Display(c));
            if (d == k || d.StartsWith(k, StringComparison.Ordinal) || k.StartsWith(d.TrimEnd('k'), StringComparison.Ordinal) ||
                string.Equals(c.ToString(), s.Trim(), StringComparison.OrdinalIgnoreCase))
                return c;
        }
        return RecipientCategory.Egyeb;
    }
}

/// <summary>Címjegyzék-bejegyzés. Egy szervezethez több cím tartozhat.</summary>
public sealed class Recipient
{
    public long Id { get; set; }
    /// <summary>Szervezet neve vagy magánszemély neve.</summary>
    public string Name { get; set; } = "";
    /// <summary>Szervezeti egység (pl. „Polgármesteri Hivatal”, „Főépítészi Iroda”).</summary>
    public string Department { get; set; } = "";
    /// <summary>Kapcsolattartó (pl. „Dr. Minta Anna főépítész”).</summary>
    public string ContactName { get; set; } = "";
    public string Email { get; set; } = "";
    public string Phone { get; set; } = "";
    public RecipientCategory Category { get; set; }
    public bool IsFavorite { get; set; }
    public DateTime? LastUsedAt { get; set; }
    public int UseCount { get; set; }
    public string Note { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
    public List<PostalAddress> Addresses { get; set; } = new();

    public PostalAddress PrimaryAddress => Addresses.Count > 0 ? Addresses[0] : (Addresses.AddAndReturn(new PostalAddress()));

    public string DisplayName => string.IsNullOrWhiteSpace(Department) ? Name : $"{Name} – {Department}";

    public Recipient Clone()
    {
        var r = (Recipient)MemberwiseClone();
        r.Addresses = Addresses.Select(a => a.Clone()).ToList();
        return r;
    }
}

[Flags]
public enum PostalServices
{
    None = 0,
    /// <summary>Ajánlott.</summary>
    Registered = 1 << 0,
    /// <summary>Tértivevény.</summary>
    ReturnReceipt = 1 << 1,
    /// <summary>Elsőbbségi (PRI).</summary>
    Priority = 1 << 2,
    /// <summary>Hivatalos irat.</summary>
    OfficialDocument = 1 << 3,
    /// <summary>Saját kézbe (SK).</summary>
    PersonalDelivery = 1 << 4,
    /// <summary>Értéknyilvánítás.</summary>
    InsuredValue = 1 << 5,
    /// <summary>Csomag.</summary>
    Parcel = 1 << 6,
    /// <summary>Elektronikus kézbesítési igazolás (e-mail csatorna).</summary>
    ElectronicProof = 1 << 7,
}

/// <summary>Feladói profil. A program nem talál ki hiányzó cégadatokat: minden mező üresen indul.</summary>
public sealed class SenderProfile
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    /// <summary>Székhely (szabad szöveg).</summary>
    public string Seat { get; set; } = "";
    /// <summary>Levelezési cím (ez kerül a borítékra feladóként).</summary>
    public PostalAddress MailingAddress { get; set; } = new();
    public string ContactName { get; set; } = "";
    public string Phone { get; set; } = "";
    public string Email { get; set; } = "";
    /// <summary>Kézbesítési igazolások fogadására szolgáló e-mail-cím.</summary>
    public string ProofEmail { get; set; } = "";
    /// <summary>Eltérő visszaküldési cím (üres = a levelezési cím).</summary>
    public PostalAddress ReturnAddress { get; set; } = new();
    public bool UseDifferentReturnAddress { get; set; }
    public string LogoPath { get; set; } = "";
    public string DefaultEnvelope { get; set; } = "DL";
    public PostalServices DefaultServices { get; set; } = PostalServices.Registered;
    public ShipmentKind DefaultShipmentKind { get; set; } = ShipmentKind.Registered;
    public string DefaultPrinter { get; set; } = "";
    /// <summary>Dokumentumtípus → sablonazonosító (eltérő sablonok profilonként).</summary>
    public Dictionary<string, string> TemplateOverrides { get; set; } = new();
    /// <summary>Dokumentumtípus → nyomtatási profil neve.</summary>
    public Dictionary<string, string> PrintProfiles { get; set; } = new();
    public DateTime UpdatedAt { get; set; } = DateTime.Now;

    public PostalAddress EffectiveReturnAddress =>
        UseDifferentReturnAddress && !ReturnAddress.IsEmpty ? ReturnAddress : MailingAddress;

    public SenderProfile Clone()
    {
        var s = (SenderProfile)MemberwiseClone();
        s.MailingAddress = MailingAddress.Clone();
        s.ReturnAddress = ReturnAddress.Clone();
        s.TemplateOverrides = new(TemplateOverrides);
        s.PrintProfiles = new(PrintProfiles);
        return s;
    }

    public override string ToString() => Name;
}

internal static class ListExtensions
{
    public static T AddAndReturn<T>(this List<T> list, T item)
    {
        list.Add(item);
        return item;
    }
}
