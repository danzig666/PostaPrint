using System.Text;
using System.Xml;
using System.Xml.Schema;
using PostaPrint.Core.Model;
using PostaPrint.Integrations;
using PostaPrint.Templates;

namespace PostaPrint.Tests;

public class TemplateTests
{
    [Fact]
    public void JsonRoundTripPreservesEverything()
    {
        foreach (var t in BuiltInTemplates.All())
        {
            var json = TemplateSerializer.Serialize(t);
            var back = TemplateSerializer.Deserialize(json);
            Assert.Equal(json, TemplateSerializer.Serialize(back));
        }
    }

    [Fact]
    public void PackageRoundTripWithBackground()
    {
        using var tmp = new TempDir();
        var srcDir = Directory.CreateDirectory(Path.Combine(tmp.Path, "src")).FullName;
        File.WriteAllBytes(Path.Combine(srcDir, "hatter.png"), new byte[] { 0x89, 0x50, 0x4E, 0x47 });
        var t = BuiltInTemplates.Envelope(EnvelopeSizes.Find("C6")!);
        t.Pages[0].Background = new BackgroundSpec { File = "hatter.png", Opacity = 0.5 };
        var pkg = tmp.File("sablon" + TemplatePackage.Extension);
        TemplatePackage.Export(t, srcDir, pkg);
        var root = Path.Combine(tmp.Path, "Sablonok");
        var imported = TemplatePackage.Import(pkg, root, newId: true);
        Assert.NotEqual(t.Id, imported.Id);
        Assert.Equal(t.Size.Width, imported.Size.Width);
        Assert.Equal(0.5, imported.Pages[0].Background!.Opacity);
        Assert.True(Directory.EnumerateFiles(root, "hatter.png", SearchOption.AllDirectories).Any());
    }

    [Fact]
    public void SchemaZeroIsMigrated()
    {
        var json = TemplateSerializer.Serialize(BuiltInTemplates.Cn07()).Replace("\"schemaVersion\": 1", "\"schemaVersion\": 0");
        Assert.Equal(1, TemplateSerializer.Deserialize(json).SchemaVersion);
    }

    [Theory]
    [InlineData("service.registered", true)]
    [InlineData("!service.registered", false)]
    [InlineData("service.registered && !service.personal", true)]
    [InlineData("(service.personal || service.registered) && kind == 'Ajánlott'", true)]
    [InlineData("kind != 'Ajánlott'", false)]
    [InlineData("", true)]
    public void ConditionEvaluation(string cond, bool expected)
    {
        var d = new DocumentData();
        d.SetFlag("service.registered", true);
        d["kind"] = "Ajánlott";
        Assert.Equal(expected, ConditionEvaluator.Evaluate(cond, d));
    }

    [Fact]
    public void ConditionSyntaxErrorReported()
    {
        Assert.False(ConditionEvaluator.TryValidate("a && (b", out var err));
        Assert.False(string.IsNullOrEmpty(err));
    }

    [Fact]
    public void ProofRecipientFieldOnlyWhenRequested()
    {
        var s = Samples.Shipment(ShipmentKind.RegisteredReturnReceipt, ServiceRules.ServicesFor(ShipmentKind.RegisteredReturnReceipt));
        Assert.Equal("", DocumentDataBuilder.Build(s)["proof.recipient"]);
        s.FillProofRecipientField = true;
        s.ProofEmail = "igazolas@pelda.invalid";
        Assert.Equal("igazolas@pelda.invalid", DocumentDataBuilder.Build(s)["proof.recipient"]);
    }
}

public class ImportTests
{
    [Fact]
    public void CsvWindows1250WithSemicolons()
    {
        using var tmp = new TempDir();
        var path = tmp.File("cimek.csv");
        var text = "Név;Irányítószám;Település;Közterület;Jelleg;Házszám\r\n\"Kovács, Ödön\";1234;Mintaváros;Fő;tér;12\r\nŐrség Kft.;9941;Őriszentpéter;Kossuth;utca;1/A\r\n";
        File.WriteAllBytes(path, CodePagesHelper.Win1250.GetBytes(text));
        var t = CsvReader.Read(path);
        Assert.Equal(6, t.Headers.Count);
        Assert.Equal("Kovács, Ödön", t.Rows[0][0]);
        Assert.Equal("Őriszentpéter", t.Rows[1][2]);

        var map = RecipientImporter.AutoMap(t);
        var rows = RecipientImporter.Convert(t, map);
        Assert.Equal(2, rows.Count);
        Assert.Equal("1234", rows[0].Recipient.PrimaryAddress.PostalCode);
        Assert.Equal("tér", rows[0].Recipient.PrimaryAddress.StreetType);
    }

    [Fact]
    public void CsvUtf8BomAndQuotedNewlines()
    {
        var t = CsvReader.Parse("a,b\n\"több\nsoros\",\"idéző \"\"jel\"\"\"\n", ',');
        Assert.Equal("több\nsoros", t.Rows[0][0]);
        Assert.Equal("idéző \"jel\"", t.Rows[0][1]);
        Assert.Equal("ű", CsvReader.Decode(new byte[] { 0xEF, 0xBB, 0xBF, 0xC5, 0xB1 }));
    }

    [Fact]
    public void XlsxRoundTripKeepsLeadingZeros()
    {
        using var tmp = new TempDir();
        var path = tmp.File("t.xlsx");
        XlsxIo.Write(path, "Címek", new[] { "Név", "Irsz", "Házszám" }, new[] { (IReadOnlyList<string>)new[] { "Árvíztűrő Bt.", "0123", "007" } });
        var t = XlsxIo.Read(path);
        Assert.Equal("Árvíztűrő Bt.", t.Rows[0][0]);
        Assert.Equal("0123", t.Rows[0][1]);
        Assert.Equal("007", t.Rows[0][2]);
    }

    [Fact]
    public void DuplicatesInFileMarked()
    {
        var t = CsvReader.Parse("Név;Irsz;Település;Cím\nMinta Bt.;1234;Mintaváros;Fő tér 1.\nMINTA BT.;1234;Mintaváros;Fő tér 1.\n", ';');
        var rows = RecipientImporter.Convert(t, RecipientImporter.AutoMap(t));
        RecipientImporter.MarkDuplicates(rows);
        Assert.False(rows[0].IsDuplicateInFile);
        Assert.True(rows[1].IsDuplicateInFile);
    }

    [Fact]
    public void VCardParsed()
    {
        var list = VCardReader.Parse("BEGIN:VCARD\r\nVERSION:3.0\r\nFN:Minta Péter\r\nORG:Minta Kft.\r\nADR;TYPE=WORK:;;Fő tér 12.;Mintaváros;;1234;Magyarország\r\nEMAIL:peter@pelda.invalid\r\nEND:VCARD\r\n");
        var r = Assert.Single(list);
        Assert.Equal("1234", r.PrimaryAddress.PostalCode);
        Assert.Equal("Mintaváros", r.PrimaryAddress.City);
    }

    [Fact]
    public void TrackingIdsFromText()
    {
        var id = Samples.DomesticId("RL", "000000555");
        Assert.Equal(new[] { id }, TrackingIdImporter.FromText($"azonosító: {id}\nmás szöveg"));
    }
}

public class EfjTests
{
    private static EfjExporter.EfjHeader Header() => new()
    {
        CustomerCode = "1234567890", ContractCode = "12345678", SenderName = "Minta Feladó Bt.",
        SenderPostalCode = "9700", SenderCity = "Szombathely", SenderAddress = "Minta utca 1.", ReturnReceiptMode = "1",
    };

    private static List<Shipment> Items()
    {
        var a = Samples.Shipment(ShipmentKind.RegisteredReturnReceipt, ServiceRules.ServicesFor(ShipmentKind.RegisteredReturnReceipt));
        a.TrackingNumber = Samples.DomesticId("RL", "000000777");
        a.WeightGrams = 50;
        return new List<Shipment> { a };
    }

    [Fact]
    public void ValidationBlocksMissingData()
    {
        var items = Items();
        items[0].WeightGrams = null;
        var h = Header(); h.CustomerCode = "123";
        var p = EfjExporter.Validate(h, items);
        Assert.Contains(p, x => x.Message.Contains("vevőkód"));
        Assert.Contains(p, x => x.Message.Contains("tömeg"));
        h = Header(); h.ReturnReceiptMode = "";
        Assert.Contains(EfjExporter.Validate(h, Items()), x => x.Message.Contains("tv_mod"));
    }

    [Fact]
    public void ExportStructureFollowsXsdOrder()
    {
        using var tmp = new TempDir();
        var path = tmp.File("efj.xml");
        EfjExporter.Export(path, Header(), Items(), new DateTime(2026, 12, 4, 10, 30, 0));
        var raw = File.ReadAllBytes(path);
        Assert.Contains("windows-1250", Encoding.ASCII.GetString(raw, 0, 60), StringComparison.OrdinalIgnoreCase);
        var doc = new XmlDocument();
        doc.Load(path);
        Assert.Equal("261204_103000", doc.SelectSingleNode("/jegyzek_adatok/efj_adatok/efj_zaras")!.InnerText);
        var tetel = doc.SelectSingleNode("//nyilvantartott_tetel")!;
        var names = tetel.ChildNodes.Cast<XmlNode>().Select(n => n.Name).ToList();
        Assert.Equal(new[] { "sorszam", "azonosito", "alapszolg", "suly", "kulonszolgok", "cimzett_nev", "cimzett_irsz", "cimzett_hely",
            "cimzett_kozterulet_nev", "cimzett_kozterulet_jelleg", "cimzett_hazszam", "tv_mod", "tv_vonalkod", "tv_vonalkod_tipus" }, names);
        Assert.Equal("K_AJN,K_TEV", tetel["kulonszolgok"]!.InnerText);
    }

    private static List<Shipment> MixedItems()
    {
        var list = Items();
        var official = Samples.Shipment(ShipmentKind.OfficialDocument, ServiceRules.ServicesFor(ShipmentKind.OfficialDocument));
        official.InternalId = "PP-2026-000002";
        official.TrackingNumber = Samples.DomesticId("RL", "000000778");
        official.WeightGrams = 20;
        official.OfficialNoticeType = "A/1";
        list.Add(official);
        var insured = Samples.Shipment(ShipmentKind.Registered, ServiceRules.ServicesFor(ShipmentKind.Registered, PostalServices.InsuredValue | PostalServices.PersonalDelivery));
        insured.InternalId = "PP-2026-000003";
        insured.TrackingNumber = Samples.DomesticId("RL", "000000779");
        insured.WeightGrams = 120;
        insured.InsuredAmount = 50000;
        insured.Recipient.Address = new PostalAddress { PostalCode = "1234", City = "Mintaváros", PoBox = "12" };
        list.Add(insured);
        return list;
    }

    [Fact]
    public void MixedItemsHaveServiceCodesAndOptionalElements()
    {
        using var tmp = new TempDir();
        var path = tmp.File("efj.xml");
        EfjExporter.Export(path, Header(), MixedItems());
        var doc = new XmlDocument();
        doc.Load(path);
        var items = doc.SelectNodes("//nyilvantartott_tetel")!.Cast<XmlNode>().ToList();
        Assert.Equal(3, items.Count);
        Assert.Equal("A_15_HIV", items[1]["alapszolg"]!.InnerText);
        Assert.Equal("A/1", items[1]["hiv_ertesito"]!.InnerText);
        Assert.Equal("K_AJN,K_SKZ,K_ENY", items[2]["kulonszolgok"]!.InnerText);
        Assert.Equal("50000", items[2]["eny_osszeg"]!.InnerText);
        Assert.Equal("12", items[2]["cimzett_postafiok"]!.InnerText);
    }

    /// <summary>Az XSD a Posta tulajdona, nincs a tárolóban: a POSTAPRINT_EFJ_XSD változóval adható meg.</summary>
    [Fact]
    public void ExportValidatesAgainstOfficialXsdWhenAvailable()
    {
        var xsd = Environment.GetEnvironmentVariable("POSTAPRINT_EFJ_XSD");
        if (string.IsNullOrEmpty(xsd) || !File.Exists(xsd)) return;
        using var tmp = new TempDir();
        var path = tmp.File("efj.xml");
        EfjExporter.Export(path, Header(), MixedItems());
        var settings = new XmlReaderSettings { ValidationType = ValidationType.Schema, DtdProcessing = DtdProcessing.Ignore };
        settings.Schemas.XmlResolver = new XmlUrlResolver();
        settings.Schemas.Add(null, xsd);
        settings.Schemas.Compile();
        Assert.True(settings.Schemas.GlobalElements.Contains(new XmlQualifiedName("jegyzek_adatok")), "Az XSD gyökéreleme nem található.");
        settings.ValidationFlags |= XmlSchemaValidationFlags.ReportValidationWarnings;
        var errors = new List<string>();
        settings.ValidationEventHandler += (_, e) => errors.Add($"{e.Severity}: {e.Message}");
        using (var r = XmlReader.Create(path, settings)) while (r.Read()) { }
        Assert.True(errors.Count == 0, string.Join("\n", errors));
    }
}

public class SampleDataTests
{
    [Fact]
    public void BundledSampleCsvImportsCleanly()
    {
        var dir = AppContext.BaseDirectory;
        string? path = null;
        for (var d = new DirectoryInfo(dir); d != null; d = d.Parent)
        {
            var p = Path.Combine(d.FullName, "samples", "minta-cimzettek.csv");
            if (File.Exists(p)) { path = p; break; }
        }
        Assert.NotNull(path);
        var t = CsvReader.Read(path!);
        var rows = RecipientImporter.Convert(t, RecipientImporter.AutoMap(t));
        Assert.Equal(7, rows.Count);
        Assert.DoesNotContain(rows, r => r.HasErrors);
        var foreign = rows.Single(r => r.Recipient.Name == "Musterfirma GmbH").Recipient.PrimaryAddress;
        Assert.False(foreign.IsDomestic);
        Assert.Equal("123", rows.Single(r => r.Recipient.Name == "Mintahatóság Hivatala").Recipient.PrimaryAddress.PoBox);
    }
}
