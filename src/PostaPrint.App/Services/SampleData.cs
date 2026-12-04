using PostaPrint.Core.Model;

namespace PostaPrint.App.Services;

/// <summary>Kitalált mintaadatok a sablonszerkesztő előnézetéhez (nem valós címek).</summary>
public static class SampleData
{
    public static Shipment Shipment()
    {
        // Mindig kitalált feladó: valódi profilhoz nem társítunk kitalált címet.
        var sender = new SenderProfile
        {
            Name = "Minta Feladó Bt.",
            MailingAddress = new PostalAddress { PostalCode = "0000", City = "Feladóváros", StreetName = "Minta", StreetType = "utca", HouseNumber = "1." },
        };
        return new Shipment
        {
            InternalId = "PP-MINTA-000001",
            Sender = sender,
            Recipient = new RecipientSnapshot
            {
                Name = "Mintaváros Önkormányzata",
                Department = "Polgármesteri Hivatal",
                ContactName = "Minta Jegyző",
                Address = new PostalAddress { PostalCode = "1234", City = "Mintaváros", StreetName = "Fő", StreetType = "tér", HouseNumber = "12." },
            },
            Kind = ShipmentKind.RegisteredReturnReceipt,
            Services = ServiceRules.ServicesFor(ShipmentKind.RegisteredReturnReceipt),
            EnvelopeCode = "C5",
            FileNumber = "MINTA-123/2026",
            ProjectName = "Mintaprojekt",
            ProofEmail = "igazolas@pelda.invalid",
            FillProofRecipientField = true,
        };
    }
}
