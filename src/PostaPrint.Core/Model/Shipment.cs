namespace PostaPrint.Core.Model;

/// <summary>Küldeménytípus (a felületen választható munkafolyamatok).</summary>
public enum ShipmentKind
{
    /// <summary>Közönséges (nem könyvelt) levél – csak boríték.</summary>
    Ordinary = 0,
    /// <summary>Belföldi ajánlott levél.</summary>
    Registered,
    /// <summary>Belföldi ajánlott, tértivevényes levél (2021 óta: feladóvevényen jelölve, sárga jelzővel, kézbesítési igazolással).</summary>
    RegisteredReturnReceipt,
    /// <summary>Hivatalos irat (csak jogszabályban meghatározott eljárásban).</summary>
    OfficialDocument,
    /// <summary>Nemzetközi ajánlott levél.</summary>
    InternationalRegistered,
    /// <summary>Nemzetközi ajánlott, tértivevényes levél (CN 07).</summary>
    InternationalReturnReceipt,
}

public enum ShipmentStatus
{
    Draft = 0,
    ReadyToPrint,
    SentToQueue,
    PrintedConfirmed,
    Posted,
    Delivered,
    DeliveryFailed,
    Returned,
}

public enum DocumentKind
{
    Envelope,
    /// <summary>Könyvelt küldemény feladóvevénye (3000220).</summary>
    PostingReceipt,
    /// <summary>Nemzetközi tértivevény (CN 07).</summary>
    InternationalReturnReceipt,
    /// <summary>Korábbi belföldi tértivevénylap – történeti, alapértelmezésben nem használható.</summary>
    LegacyDomesticReturnReceipt,
    /// <summary>Címke / etikett.</summary>
    Label,
    /// <summary>Ablakos borítékhoz belső címirat.</summary>
    WindowInsert,
    /// <summary>Importált hivatalos címirat (ePostakönyv PDF).</summary>
    ImportedAddressLabel,
    CalibrationPage,
    Custom,
}

public static class ShipmentNames
{
    public static string Display(ShipmentKind k) => k switch
    {
        ShipmentKind.Ordinary => "Közönséges levél",
        ShipmentKind.Registered => "Ajánlott levél",
        ShipmentKind.RegisteredReturnReceipt => "Ajánlott, tértivevényes levél",
        ShipmentKind.OfficialDocument => "Hivatalos irat",
        ShipmentKind.InternationalRegistered => "Nemzetközi ajánlott levél",
        ShipmentKind.InternationalReturnReceipt => "Nemzetközi ajánlott, tértivevényes (CN 07)",
        _ => k.ToString(),
    };

    public static string Display(ShipmentStatus s) => s switch
    {
        ShipmentStatus.Draft => "Piszkozat",
        ShipmentStatus.ReadyToPrint => "Nyomtatásra előkészítve",
        ShipmentStatus.SentToQueue => "Nyomtatási sorba küldve",
        ShipmentStatus.PrintedConfirmed => "Nyomtatva (megerősítve)",
        ShipmentStatus.Posted => "Feladva",
        ShipmentStatus.Delivered => "Kézbesítve",
        ShipmentStatus.DeliveryFailed => "Sikertelen kézbesítés",
        ShipmentStatus.Returned => "Visszaérkezett",
        _ => s.ToString(),
    };

    public static string Display(DocumentKind d) => d switch
    {
        DocumentKind.Envelope => "Boríték",
        DocumentKind.PostingReceipt => "Feladóvevény",
        DocumentKind.InternationalReturnReceipt => "Nemzetközi tértivevény (CN 07)",
        DocumentKind.LegacyDomesticReturnReceipt => "Régi belföldi tértivevény (történeti)",
        DocumentKind.Label => "Etikett",
        DocumentKind.WindowInsert => "Ablakos boríték címirata",
        DocumentKind.ImportedAddressLabel => "Importált címirat",
        DocumentKind.CalibrationPage => "Kalibrációs teszt",
        DocumentKind.Custom => "Egyedi nyomtatvány",
        _ => d.ToString(),
    };

    /// <summary>Fájlnévbe illő rövid név (ékezet nélkül).</summary>
    public static string FileToken(DocumentKind d) => d switch
    {
        DocumentKind.Envelope => "Boritek",
        DocumentKind.PostingReceipt => "Feladoveveny",
        DocumentKind.InternationalReturnReceipt => "Tertiveveny_CN07",
        DocumentKind.LegacyDomesticReturnReceipt => "Tertiveveny_regi",
        DocumentKind.Label => "Etikett",
        DocumentKind.WindowInsert => "Cimirat",
        DocumentKind.ImportedAddressLabel => "Cimirat_import",
        DocumentKind.CalibrationPage => "Kalibracio",
        _ => "Nyomtatvany",
    };

    public static string Display(PostalServices s)
    {
        var parts = new List<string>();
        if (s.HasFlag(PostalServices.Registered)) parts.Add("ajánlott");
        if (s.HasFlag(PostalServices.ReturnReceipt)) parts.Add("tértivevény");
        if (s.HasFlag(PostalServices.Priority)) parts.Add("elsőbbségi");
        if (s.HasFlag(PostalServices.OfficialDocument)) parts.Add("hivatalos irat");
        if (s.HasFlag(PostalServices.PersonalDelivery)) parts.Add("saját kézbe");
        if (s.HasFlag(PostalServices.InsuredValue)) parts.Add("értéknyilvánítás");
        if (s.HasFlag(PostalServices.Parcel)) parts.Add("csomag");
        if (s.HasFlag(PostalServices.ElectronicProof)) parts.Add("e-kézbesítési igazolás");
        return parts.Count == 0 ? "–" : string.Join(", ", parts);
    }
}

/// <summary>Címzett-pillanatkép: a küldemény mentésekor rögzített adatok, amelyek a címjegyzék
/// későbbi módosításától függetlenek.</summary>
public sealed class RecipientSnapshot
{
    public long? RecipientId { get; set; }
    public string Name { get; set; } = "";
    public string Department { get; set; } = "";
    public string ContactName { get; set; } = "";
    public PostalAddress Address { get; set; } = new();

    public static RecipientSnapshot From(Recipient r, PostalAddress? a = null) => new()
    {
        RecipientId = r.Id == 0 ? null : r.Id,
        Name = r.Name,
        Department = r.Department,
        ContactName = r.ContactName,
        Address = (a ?? r.PrimaryAddress).Clone(),
    };

    public RecipientSnapshot Clone() => new()
    {
        RecipientId = RecipientId, Name = Name, Department = Department, ContactName = ContactName, Address = Address.Clone(),
    };
}

public sealed class ShipmentDocumentRef
{
    public DocumentKind Kind { get; set; }
    public string FilePath { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.Now;
}

public sealed class Shipment
{
    public long Id { get; set; }
    /// <summary>Egyedi belső azonosító, pl. „PP-2026-000123”.</summary>
    public string InternalId { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;
    public long? SenderId { get; set; }
    /// <summary>A feladó adatai a mentés pillanatában.</summary>
    public SenderProfile Sender { get; set; } = new();
    public RecipientSnapshot Recipient { get; set; } = new();
    public ShipmentKind Kind { get; set; } = ShipmentKind.Registered;
    public PostalServices Services { get; set; } = PostalServices.Registered;
    public string EnvelopeCode { get; set; } = "DL";
    /// <summary>Boríték-beállítások (ablakos, megjelenő blokkok).</summary>
    public EnvelopeOptions EnvelopeOptions { get; set; } = new();
    public string ProjectName { get; set; } = "";
    /// <summary>Iktatószám.</summary>
    public string FileNumber { get; set; } = "";
    public string InternalReference { get; set; } = "";
    public string Note { get; set; } = "";
    /// <summary>A Magyar Postától kapott hivatalos küldeményazonosító (nem generált).</summary>
    public string TrackingNumber { get; set; } = "";
    public ShipmentStatus Status { get; set; } = ShipmentStatus.Draft;
    public DateTime? PostedAt { get; set; }
    public DateTime? DeliveredAt { get; set; }
    public string DeliveryNote { get; set; } = "";
    /// <summary>Kézbesítési igazolás fájlja (PDF).</summary>
    public string ProofOfDeliveryPath { get; set; } = "";
    /// <summary>Visszaküldési e-mail a kézbesítési igazoláshoz (feladóvevény 4. rovat).</summary>
    public string ProofEmail { get; set; } = "";
    /// <summary>A feladóvevény 4. rovatának kitöltése (lábjegyzet szerinti feltételekkel).</summary>
    public bool FillProofRecipientField { get; set; }
    /// <summary>Hivatalos irat értesítő típusa (pl. „A/1”).</summary>
    public string OfficialNoticeType { get; set; } = "";
    public decimal? InsuredAmount { get; set; }
    /// <summary>Küldemény tömege grammban (az EFJ-hez kötelező; a program nem becsüli).</summary>
    public int? WeightGrams { get; set; }
    public List<ShipmentDocumentRef> Documents { get; set; } = new();
    /// <summary>Sablon-azonosító → verzió, a nyomtatáskor használt sablonokról.</summary>
    public Dictionary<string, string> TemplateVersions { get; set; } = new();
    /// <summary>Nyomtatási beállítások pillanatképe (JSON).</summary>
    public string PrintSettingsSnapshot { get; set; } = "";
    public string BatchId { get; set; } = "";

    /// <summary>Másolat új küldeményként: a postai azonosító, állapot és dokumentumok nem kerülnek át.</summary>
    public Shipment CopyAsNew() => new()
    {
        Sender = Sender.Clone(),
        SenderId = SenderId,
        Recipient = Recipient.Clone(),
        Kind = Kind,
        Services = Services,
        EnvelopeCode = EnvelopeCode,
        EnvelopeOptions = EnvelopeOptions.Clone(),
        WeightGrams = WeightGrams,
        ProjectName = ProjectName,
        FileNumber = FileNumber,
        InternalReference = InternalReference,
        Note = Note,
        ProofEmail = ProofEmail,
        FillProofRecipientField = FillProofRecipientField,
        OfficialNoticeType = OfficialNoticeType,
        InsuredAmount = InsuredAmount,
        TrackingNumber = "",
        Status = ShipmentStatus.Draft,
    };
}

/// <summary>A borítékon megjelenő blokkok és az ablakos kivitel.</summary>
public sealed class EnvelopeOptions
{
    /// <summary>Ablakos boríték: a cím a belső címiratra kerül.</summary>
    public bool Window { get; set; }
    public bool ShowSender { get; set; } = true;
    public bool ShowRecipient { get; set; } = true;
    public bool ShowLogo { get; set; } = true;
    /// <summary>Postai jelzések (Ajánlott, Tértivevény …) a borítékon.</summary>
    public bool ShowPostalMarks { get; set; } = true;

    public EnvelopeOptions Clone() => (EnvelopeOptions)MemberwiseClone();
}
