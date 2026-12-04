using PostaPrint.Core.Model;

namespace PostaPrint.Tests;

/// <summary>Ideiglenes könyvtár; a tesztek soha nem írnak a valódi %APPDATA%\PostaPrint mappába.</summary>
public sealed class TempDir : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "postaprint-test-" + Guid.NewGuid().ToString("N"));
    public TempDir() => Directory.CreateDirectory(Path);
    public string File(string name) => System.IO.Path.Combine(Path, name);
    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(Path, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}

/// <summary>A WPF-et (Application, ablakok) használó tesztek nem futnak párhuzamosan.</summary>
[CollectionDefinition("WPF", DisableParallelization = true)]
public sealed class WpfCollection { }

/// <summary>Kitalált (fiktív) mintaadatok.</summary>
public static class Samples
{
    public static SenderProfile Sender() => new()
    {
        Name = "Minta Feladó Bt.",
        MailingAddress = new PostalAddress { PostalCode = "9700", City = "Szombathely", StreetName = "Minta", StreetType = "utca", HouseNumber = "1." },
    };

    public static RecipientSnapshot Recipient(string name = "Mintaváros Önkormányzata") => new()
    {
        Name = name,
        Department = "Polgármesteri Hivatal",
        Address = new PostalAddress { PostalCode = "1234", City = "Mintaváros", StreetName = "Fő", StreetType = "tér", HouseNumber = "12." },
    };

    public static Shipment Shipment(ShipmentKind kind = ShipmentKind.Registered, PostalServices services = PostalServices.Registered) => new()
    {
        InternalId = "PP-2026-000001",
        Sender = Sender(),
        Recipient = Recipient(),
        Kind = kind,
        Services = services,
        EnvelopeCode = "C5",
    };

    /// <summary>Érvényes formátumú belföldi azonosító a nyilvános ellenőrzőszám-képlettel (csak tesztadat).</summary>
    public static string DomesticId(string prefix, string serial9) =>
        prefix + "1234" + serial9 + TrackingNumbers.DomesticCheckDigit(serial9);
}
