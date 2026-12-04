using PostaPrint.Core.Model;
using PostaPrint.Core.Text;

namespace PostaPrint.Tests;

public class TrackingTests
{
    [Fact]
    public void UpuS10PublishedExample() => Assert.Equal(9, TrackingNumbers.S10CheckDigit("47312482"));

    [Fact]
    public void DomesticCheckDigitValidates()
    {
        var id = Samples.DomesticId("RL", "000012345");
        var a = TrackingNumbers.Analyze(id.ToLowerInvariant().Insert(4, " "));
        Assert.True(a.IsValid);
        Assert.Equal(TrackingFormat.Domestic16, a.Format);
        Assert.True(a.IsDomesticRegistered);
        var wrong = id[..^1] + ((id[^1] - '0' + 1) % 10);
        Assert.False(TrackingNumbers.Analyze(wrong).IsValid);
    }

    [Fact]
    public void S10Analyze()
    {
        Assert.True(TrackingNumbers.Analyze("RR 47312482 9 HU").IsValid);
        Assert.False(TrackingNumbers.Analyze("RR473124828HU").IsValid);
    }

    [Fact]
    public void ExtractFindsOnlyValidDistinct()
    {
        var id = Samples.DomesticId("RL", "123456789");
        var text = $"Feladás: {id}, ismét {id[..2]} {id[2..6]} {id[6..15]} {id[15]}; hibás: RL12345678901230; RR473124829HU";
        var all = TrackingNumbers.ExtractAll(text);
        Assert.Equal(new[] { id, "RR473124829HU" }, all);
    }

    [Fact]
    public void TrackingUrlIsEscaped() =>
        Assert.Equal("https://www.posta.hu/nyomkovetes/nyitooldal?searchvalue=RR473124829HU", TrackingNumbers.TrackingUrl("rr 473124829 hu"));
}

public class TextTests
{
    [Fact]
    public void AccentsRemoved() => Assert.Equal("arvizturo tukorfurogep ARVIZTURO", TextNormalizer.RemoveAccents("árvíztűrő tükörfúrógép ÁRVÍZTŰRŐ"));

    [Fact]
    public void SearchIsAccentInsensitive()
    {
        var key = TextNormalizer.SearchKey("Kőszeg Város Önkormányzata, Jurisics tér 8.");
        Assert.True(TextNormalizer.MatchesAllWords(key, "koszeg onkorm"));
        Assert.True(TextNormalizer.MatchesAllWords(key, "JURISICS"));
        Assert.False(TextNormalizer.MatchesAllWords(key, "szombathely"));
    }

    [Fact]
    public void FileNameTemplateExample()
    {
        var name = FileNameTemplate.Build(FileNameTemplate.Default, new Dictionary<string, string?>
        {
            ["datum"] = "2026-12-04", ["felado"] = "KőszeghyArt Bt.", ["cimzett"] = "Mintaváros Önkormányzat",
            ["dokumentum"] = "Boríték", ["meret"] = "C5",
        });
        Assert.StartsWith("2026-12-04_KoszeghyArt", name);
        Assert.Contains("Mintavaros_Onkormanyzat", name);
        Assert.EndsWith("_Boritek_C5.pdf", name);
        Assert.DoesNotContain("__", name);
    }

    [Fact]
    public void FileNameTemplateSkipsEmptyPlaceholders()
    {
        var name = FileNameTemplate.Build("{datum}_{projekt}_{cimzett}", new Dictionary<string, string?> { ["datum"] = "2026-12-04", ["cimzett"] = "Á/B:C" });
        Assert.Equal("2026-12-04_A_B_C.pdf".Replace("A_B_C", TextNormalizer.FileSafe("Á/B:C", 50)), name);
    }

    [Fact]
    public void MakeUniqueAppendsSuffix()
    {
        using var t = new TempDir();
        File.WriteAllText(t.File("a.pdf"), "");
        Assert.Equal("a_2.pdf", Path.GetFileName(FileNameTemplate.MakeUnique(t.Path, "a.pdf")));
    }
}

public class AddressTests
{
    [Fact]
    public void DomesticLineOrder()
    {
        var lines = AddressFormatter.RecipientLines(Samples.Recipient());
        Assert.Equal("Mintaváros Önkormányzata", lines[0]);
        var cityIdx = lines.ToList().IndexOf("Mintaváros");
        Assert.True(cityIdx > 0, string.Join(" | ", lines));
        Assert.Equal("Fő tér 12.", lines[cityIdx + 1]);
        Assert.Equal("1234", lines[^1]);
    }

    [Fact]
    public void PoBoxReplacesStreet()
    {
        var r = Samples.Recipient();
        r.Address.PoBox = "12";
        var lines = AddressFormatter.RecipientLines(r);
        Assert.Contains(lines, l => l.StartsWith("Pf.", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.Contains("Fő tér", StringComparison.Ordinal));
    }

    [Fact]
    public void ForeignAddressUppercaseCountryWithEnglish()
    {
        var r = new RecipientSnapshot
        {
            Name = "Musterfirma GmbH",
            Address = new PostalAddress { Country = "Ausztria", PostalCode = "1010", City = "Wien", ForeignStreetLine = "Musterstraße 1" },
        };
        var lines = AddressFormatter.RecipientLines(r);
        Assert.Equal("Musterstraße 1", lines[1]);
        Assert.Equal("1010 WIEN", lines[2]);
        Assert.StartsWith("AUSZTRIA", lines[3]);
        Assert.Contains("AUSTRIA", lines[3]);
    }

    [Theory]
    [InlineData("012", "12.")]
    [InlineData("12", "12.")]
    [InlineData("12/B", "12/B.")]
    [InlineData("", "")]
    public void HouseNumberNormalized(string input, string expected) => Assert.Equal(expected, AddressFormatter.NormalizeHouseNumber(input));

    [Fact]
    public void ParserSplitsPastedBlock()
    {
        var p = AddressParser.Parse("Mintaváros Önkormányzata\nPolgármesteri Hivatal\n1234 Mintaváros, Fő tér 12.\ntitkarsag@pelda.invalid");
        Assert.Equal("Mintaváros Önkormányzata", p.Name);
        Assert.Equal("1234", p.Address.PostalCode);
        Assert.Equal("Mintaváros", p.Address.City);
        Assert.Equal("tér", p.Address.StreetType);
        Assert.Equal("titkarsag@pelda.invalid", p.Email);
    }

    [Fact]
    public void ValidatorFlagsBadPostcode()
    {
        var a = new PostalAddress { PostalCode = "123", City = "Mintaváros", StreetName = "Fő", StreetType = "tér", HouseNumber = "1." };
        Assert.Contains(AddressValidator.Validate(a), i => i.Severity == Severity.Error);
    }

    [Fact]
    public void EnvelopeSizesKnown()
    {
        Assert.Equal(12, EnvelopeSizes.BuiltIn.Count);
        var c5 = EnvelopeSizes.Find("C5")!;
        Assert.Equal(229, c5.LongSideMm);
        Assert.Equal(162, c5.ShortSideMm);
        var custom = EnvelopeSizes.Resolve("EGYEDI_110x220")!;
        Assert.True(custom.IsCustom);
        Assert.Equal(220, custom.LongSideMm);
        Assert.True(EnvelopeSizes.IsLarge(EnvelopeSizes.Find("C4")!.Landscape));
        Assert.False(EnvelopeSizes.IsLarge(EnvelopeSizes.Find("DL")!.Landscape));
    }

    [Fact]
    public void ServiceRulesReturnReceiptImpliesRegistered()
    {
        var s = ServiceRules.ServicesFor(ShipmentKind.RegisteredReturnReceipt);
        Assert.True(s.HasFlag(PostalServices.Registered));
        Assert.True(s.HasFlag(PostalServices.ReturnReceipt));
        Assert.Contains(DocumentKind.PostingReceipt, ServiceRules.RequiredDocuments(ShipmentKind.RegisteredReturnReceipt));
    }
}
