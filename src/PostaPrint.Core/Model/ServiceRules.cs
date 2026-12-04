namespace PostaPrint.Core.Model;

public enum Severity { Info, Warning, Error }

public sealed record ValidationIssue(Severity Severity, string Message, string Field = "")
{
    public override string ToString() => $"{(Severity == Severity.Error ? "Hiba" : Severity == Severity.Warning ? "Figyelmeztetés" : "Info")}: {Message}";
}

/// <summary>A küldeménytípusból következő szolgáltatások és a szükséges dokumentumok.</summary>
public static class ServiceRules
{
    public static PostalServices ServicesFor(ShipmentKind kind, PostalServices extras = PostalServices.None)
    {
        var s = kind switch
        {
            ShipmentKind.Ordinary => PostalServices.None,
            ShipmentKind.Registered => PostalServices.Registered,
            ShipmentKind.RegisteredReturnReceipt => PostalServices.Registered | PostalServices.ReturnReceipt,
            ShipmentKind.OfficialDocument => PostalServices.OfficialDocument | PostalServices.ReturnReceipt,
            ShipmentKind.InternationalRegistered => PostalServices.Registered,
            ShipmentKind.InternationalReturnReceipt => PostalServices.Registered | PostalServices.ReturnReceipt,
            _ => PostalServices.None,
        };
        // Kiegészítők, amelyek a típus mellett választhatók.
        const PostalServices optional = PostalServices.Priority | PostalServices.PersonalDelivery |
                                        PostalServices.InsuredValue | PostalServices.ElectronicProof;
        if (kind != ShipmentKind.Ordinary) s |= extras & optional;
        else s |= extras & PostalServices.Priority;
        return s;
    }

    /// <summary>Szolgáltatásokból visszafejtett küldeménytípus (pl. importnál).</summary>
    public static ShipmentKind KindFor(PostalServices s, bool domestic)
    {
        if (s.HasFlag(PostalServices.OfficialDocument)) return ShipmentKind.OfficialDocument;
        if (s.HasFlag(PostalServices.ReturnReceipt))
            return domestic ? ShipmentKind.RegisteredReturnReceipt : ShipmentKind.InternationalReturnReceipt;
        if (s.HasFlag(PostalServices.Registered))
            return domestic ? ShipmentKind.Registered : ShipmentKind.InternationalRegistered;
        return ShipmentKind.Ordinary;
    }

    public static bool IsBooked(ShipmentKind k) => k != ShipmentKind.Ordinary;

    /// <summary>Az adott küldeményhez szükséges dokumentumok, nyomtatási sorrendben.</summary>
    public static IReadOnlyList<DocumentKind> RequiredDocuments(ShipmentKind kind, bool windowEnvelope = false)
    {
        var list = new List<DocumentKind> { windowEnvelope ? DocumentKind.WindowInsert : DocumentKind.Envelope };
        switch (kind)
        {
            case ShipmentKind.Registered:
            case ShipmentKind.RegisteredReturnReceipt:
            case ShipmentKind.OfficialDocument:
            case ShipmentKind.InternationalRegistered:
                list.Add(DocumentKind.PostingReceipt);
                break;
            case ShipmentKind.InternationalReturnReceipt:
                list.Add(DocumentKind.PostingReceipt);
                list.Add(DocumentKind.InternationalReturnReceipt);
                break;
        }
        return list;
    }

    public static IReadOnlyList<ValidationIssue> Validate(Shipment s)
    {
        var issues = new List<ValidationIssue>();
        var a = s.Recipient.Address;
        if (string.IsNullOrWhiteSpace(s.Recipient.Name))
            issues.Add(new(Severity.Error, "A címzett neve hiányzik.", "Name"));
        issues.AddRange(AddressValidator.Validate(a));

        var domestic = a.IsDomestic;
        if (!domestic && s.Kind is ShipmentKind.Registered or ShipmentKind.RegisteredReturnReceipt or ShipmentKind.OfficialDocument)
            issues.Add(new(Severity.Warning, "Külföldi címhez nemzetközi küldeménytípust válasszon.", "Kind"));
        if (domestic && s.Kind is ShipmentKind.InternationalRegistered or ShipmentKind.InternationalReturnReceipt)
            issues.Add(new(Severity.Warning, "Belföldi címhez belföldi küldeménytípust válasszon.", "Kind"));

        if (s.Services.HasFlag(PostalServices.ReturnReceipt) && !s.Services.HasFlag(PostalServices.Registered) &&
            !s.Services.HasFlag(PostalServices.OfficialDocument))
            issues.Add(new(Severity.Error, "Tértivevény csak ajánlott küldeményhez vehető igénybe.", "Services"));

        if (s.Kind == ShipmentKind.OfficialDocument)
            issues.Add(new(Severity.Warning,
                "Hivatalos irat csak jogszabályban meghatározott eljárásban adható fel; papíralapú feladóvevényen csak az ePostakönyv nem működése esetén tölthető (3000220 hátoldal, 2. lábjegyzet).",
                "Kind"));

        if (string.IsNullOrWhiteSpace(s.Sender.Name))
            issues.Add(new(Severity.Error, "Nincs feladó kiválasztva.", "Sender"));
        else if (s.Sender.MailingAddress.IsEmpty)
            issues.Add(new(Severity.Warning, "A feladói profilban nincs megadva levelezési cím.", "Sender"));

        if (!string.IsNullOrWhiteSpace(s.TrackingNumber))
        {
            var t = TrackingNumbers.Analyze(s.TrackingNumber);
            if (!t.IsValid)
                issues.Add(new(Severity.Warning, $"A küldeményazonosító formátuma nem ellenőrizhető: {t.Message}", "TrackingNumber"));
        }

        if (s.Services.HasFlag(PostalServices.ElectronicProof) && string.IsNullOrWhiteSpace(s.ProofEmail))
            issues.Add(new(Severity.Warning, "Elektronikus kézbesítési igazoláshoz adjon meg e-mail-címet.", "ProofEmail"));
        return issues;
    }
}
