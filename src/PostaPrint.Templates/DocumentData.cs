using System.Globalization;
using System.Text.RegularExpressions;
using PostaPrint.Core.Model;

namespace PostaPrint.Templates;

/// <summary>A sablonok adatforrása: kulcs → szöveg. Logikai értékek „1”/„” formában.</summary>
public sealed partial class DocumentData
{
    private readonly Dictionary<string, string> _values = new(StringComparer.OrdinalIgnoreCase);

    public string this[string key]
    {
        get => _values.TryGetValue(key, out var v) ? v : "";
        set => _values[key] = value ?? "";
    }

    public void SetFlag(string key, bool value) => _values[key] = value ? "1" : "";
    public bool Flag(string key) => IsTruthy(this[key]);
    public IReadOnlyDictionary<string, string> Values => _values;

    public static bool IsTruthy(string? v) =>
        !string.IsNullOrWhiteSpace(v) && v != "0" && !v.Equals("false", StringComparison.OrdinalIgnoreCase) &&
        !v.Equals("nem", StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"\{(?<k>[A-Za-z0-9_.]+)\}")]
    private static partial Regex Placeholder();

    /// <summary>„{sender.name} – {project}” jellegű kifejezések behelyettesítése.</summary>
    public string Expand(string template) =>
        string.IsNullOrEmpty(template) ? "" : Placeholder().Replace(template, m => this[m.Groups["k"].Value]);

    /// <summary>Elem szövege: Binding (ha van) vagy kibontott Text.</summary>
    public string TextFor(TemplateElement e)
    {
        if (e.Type == ElementType.StaticText) return Expand(e.Text);
        if (!string.IsNullOrEmpty(e.Binding)) return this[e.Binding];
        return Expand(e.Text);
    }
}

/// <summary>Az elérhető adatmezők listája a sablonszerkesztőhöz (magyar megnevezéssel).</summary>
public static class FieldCatalog
{
    public sealed record Field(string Key, string Label, bool IsFlag = false, bool IsMultiline = false);

    public static readonly IReadOnlyList<Field> All = new[]
    {
        new Field("sender.name", "Feladó neve"),
        new Field("sender.lines", "Feladó teljes címblokkja", IsMultiline: true),
        new Field("sender.addressLine1", "Feladó címe – 1. sor (irányítószám, település)"),
        new Field("sender.addressLine2", "Feladó címe – 2. sor (közterület, házszám)"),
        new Field("sender.addressOneLine", "Feladó címe egy sorban"),
        new Field("sender.contact", "Feladó kapcsolattartója"),
        new Field("sender.phone", "Feladó telefonszáma"),
        new Field("sender.email", "Feladó e-mail-címe"),
        new Field("sender.seat", "Feladó székhelye"),
        new Field("sender.logo", "Feladó logója (fájl)"),
        new Field("return.name", "Visszaküldési név"),
        new Field("return.city", "Visszaküldési település"),
        new Field("return.street", "Visszaküldési utca, házszám"),
        new Field("return.postalCode", "Visszaküldési irányítószám"),
        new Field("return.lines", "Visszaküldési cím blokk", IsMultiline: true),
        new Field("proof.recipient", "Kézbesítési igazolás címzettje (e-mail vagy postai cím)"),
        new Field("proof.email", "Kézbesítési igazolás e-mail-címe"),
        new Field("recipient.name", "Címzett neve"),
        new Field("recipient.department", "Címzett szervezeti egysége"),
        new Field("recipient.contact", "Címzett kapcsolattartója"),
        new Field("recipient.lines", "Címzett teljes címblokkja", IsMultiline: true),
        new Field("recipient.addressLine1", "Címzett címe – 1. sor (irányítószám, település)"),
        new Field("recipient.addressLine2", "Címzett címe – 2. sor (közterület, házszám)"),
        new Field("recipient.addressOneLine", "Címzett címe egy sorban"),
        new Field("recipient.postalCode", "Címzett irányítószáma"),
        new Field("recipient.city", "Címzett települése"),
        new Field("recipient.street", "Címzett közterület, házszám"),
        new Field("recipient.country", "Címzett országa"),
        new Field("recipient.domestic", "Belföldi címzett", IsFlag: true),
        new Field("tracking.number", "Küldeményazonosító"),
        new Field("tracking.formatted", "Küldeményazonosító (tagolt)"),
        new Field("shipment.kind", "Küldemény típusa"),
        new Field("shipment.internalId", "Belső azonosító"),
        new Field("project", "Projekt megnevezése"),
        new Field("fileNumber", "Iktatószám"),
        new Field("internalRef", "Belső hivatkozási szám"),
        new Field("note", "Megjegyzés"),
        new Field("date", "Dátum (ÉÉÉÉ.HH.NN.)"),
        new Field("officialNotice", "Hivatalos irat értesítő típusa"),
        new Field("insuredAmount", "Értéknyilvánítás összege"),
        new Field("service.registered", "Ajánlott", IsFlag: true),
        new Field("service.returnReceipt", "Tértivevény", IsFlag: true),
        new Field("service.priority", "Elsőbbségi", IsFlag: true),
        new Field("service.official", "Hivatalos irat", IsFlag: true),
        new Field("service.personal", "Saját kézbe", IsFlag: true),
        new Field("service.insured", "Értéknyilvánítás", IsFlag: true),
        new Field("service.parcel", "Csomag", IsFlag: true),
        new Field("service.eproof", "Elektronikus kézbesítési igazolás", IsFlag: true),
        new Field("service.letter", "Levél (nem csomag)", IsFlag: true),
        new Field("option.showSender", "Feladó megjelenítése", IsFlag: true),
        new Field("option.showRecipient", "Címzett megjelenítése", IsFlag: true),
        new Field("option.showLogo", "Logó megjelenítése", IsFlag: true),
        new Field("option.postalMarks", "Postai jelölések megjelenítése", IsFlag: true),
        new Field("option.barcodeAllowed", "Saját vonalkód nyomtatása engedélyezett", IsFlag: true),
    };

    public static string LabelFor(string key) => All.FirstOrDefault(f => f.Key.Equals(key, StringComparison.OrdinalIgnoreCase))?.Label ?? key;
}

public sealed class DocumentOptions
{
    public bool ShowSender { get; set; } = true;
    public bool ShowRecipient { get; set; } = true;
    public bool ShowLogo { get; set; } = true;
    public bool ShowPostalMarks { get; set; } = true;
    public bool BarcodeAllowed { get; set; }
    public AddressFormatOptions AddressFormat { get; set; } = new();
}

public static class DocumentDataBuilder
{
    public static DocumentData Build(Shipment s, DocumentOptions? o = null, DateTime? date = null)
    {
        o ??= new DocumentOptions();
        var d = new DocumentData();
        var sender = s.Sender;
        var senderLines = AddressFormatter.SenderLines(sender);
        d["sender.name"] = sender.Name;
        d["sender.lines"] = string.Join("\n", senderLines);
        var (s1, s2) = TwoLineAddress(sender.MailingAddress);
        d["sender.addressLine1"] = s1;
        d["sender.addressLine2"] = s2;
        d["sender.addressOneLine"] = OneLine(sender.MailingAddress);
        d["sender.contact"] = sender.ContactName;
        d["sender.phone"] = sender.Phone;
        d["sender.email"] = sender.Email;
        d["sender.seat"] = sender.Seat;
        d["sender.logo"] = sender.LogoPath;

        var ret = sender.EffectiveReturnAddress;
        d["return.name"] = sender.Name;
        d["return.city"] = ret.City;
        d["return.street"] = ret.IsDomestic && !string.IsNullOrWhiteSpace(ret.PoBox) ? AddressFormatter.PoBoxLine(ret.PoBox) : AddressFormatter.StreetLine(ret);
        d["return.postalCode"] = ret.PostalCode;
        d["return.lines"] = string.Join("\n", AddressFormatter.Lines(sender.Name, "", "", ret, new AddressFormatOptions()));

        var proofEmail = !string.IsNullOrWhiteSpace(s.ProofEmail) ? s.ProofEmail : sender.ProofEmail;
        d["proof.email"] = proofEmail;
        // A feladóvevény 4. rovata csak kifejezett kérésre kerül kitöltésre (3000220 hátoldal, 4. lábjegyzet).
        if (s.FillProofRecipientField)
        {
            d["proof.recipient"] = !string.IsNullOrWhiteSpace(proofEmail)
                ? proofEmail
                : sender.UseDifferentReturnAddress ? $"{sender.Name}, {OneLine(ret)}" : "";
        }

        var r = s.Recipient;
        d["recipient.name"] = r.Name;
        d["recipient.department"] = r.Department;
        d["recipient.contact"] = r.ContactName;
        d["recipient.lines"] = string.Join("\n", AddressFormatter.RecipientLines(r, o.AddressFormat));
        var (r1, r2) = TwoLineAddress(r.Address);
        d["recipient.addressLine1"] = r1;
        d["recipient.addressLine2"] = r2;
        d["recipient.addressOneLine"] = OneLine(r.Address);
        d["recipient.postalCode"] = r.Address.PostalCode;
        d["recipient.city"] = r.Address.City;
        d["recipient.street"] = AddressFormatter.StreetLine(r.Address);
        d["recipient.country"] = r.Address.IsDomestic ? "Magyarország" : r.Address.Country;
        d.SetFlag("recipient.domestic", r.Address.IsDomestic);

        d["tracking.number"] = TrackingNumbers.Normalize(s.TrackingNumber);
        d["tracking.formatted"] = TrackingNumbers.Format(s.TrackingNumber);
        d["shipment.kind"] = ShipmentNames.Display(s.Kind);
        d["shipment.internalId"] = s.InternalId;
        d["project"] = s.ProjectName;
        d["fileNumber"] = s.FileNumber;
        d["internalRef"] = s.InternalReference;
        d["note"] = s.Note;
        d["date"] = (date ?? DateTime.Today).ToString("yyyy.MM.dd.", CultureInfo.InvariantCulture);
        d["officialNotice"] = s.OfficialNoticeType;
        d["insuredAmount"] = s.InsuredAmount?.ToString("N0", CultureInfo.GetCultureInfo("hu-HU")) ?? "";

        var sv = s.Services;
        d.SetFlag("service.registered", sv.HasFlag(PostalServices.Registered));
        d.SetFlag("service.returnReceipt", sv.HasFlag(PostalServices.ReturnReceipt));
        d.SetFlag("service.priority", sv.HasFlag(PostalServices.Priority));
        d.SetFlag("service.official", sv.HasFlag(PostalServices.OfficialDocument));
        d.SetFlag("service.personal", sv.HasFlag(PostalServices.PersonalDelivery));
        d.SetFlag("service.insured", sv.HasFlag(PostalServices.InsuredValue));
        d.SetFlag("service.parcel", sv.HasFlag(PostalServices.Parcel));
        d.SetFlag("service.eproof", sv.HasFlag(PostalServices.ElectronicProof));
        d.SetFlag("service.letter", !sv.HasFlag(PostalServices.Parcel));

        d.SetFlag("option.showSender", o.ShowSender);
        d.SetFlag("option.showRecipient", o.ShowRecipient);
        d.SetFlag("option.showLogo", o.ShowLogo && !string.IsNullOrWhiteSpace(sender.LogoPath));
        d.SetFlag("option.postalMarks", o.ShowPostalMarks);
        d.SetFlag("option.barcodeAllowed", o.BarcodeAllowed);
        return d;
    }

    /// <summary>
    /// Kétsoros cím (feladóvevény rovataihoz): 1. sor irányítószám + település, 2. sor közterület
    /// (külföldnél 1. sor utcacím, 2. sor irányítószám + település + ország).
    /// </summary>
    public static (string, string) TwoLineAddress(PostalAddress a)
    {
        if (a.IsEmpty) return ("", "");
        if (a.IsDomestic)
        {
            var street = !string.IsNullOrWhiteSpace(a.PoBox) ? AddressFormatter.PoBoxLine(a.PoBox) : AddressFormatter.StreetLine(a);
            var city = string.IsNullOrWhiteSpace(a.District) ? a.City : $"{a.City} {a.District}";
            return (JoinNonEmpty(" ", a.PostalCode, city), street);
        }
        var st = string.IsNullOrWhiteSpace(a.ForeignStreetLine) ? AddressFormatter.StreetLine(a) : a.ForeignStreetLine;
        return (st, JoinNonEmpty(" ", a.PostalCode, a.City, string.IsNullOrWhiteSpace(a.Country) ? "" : "– " + a.Country));
    }

    public static string OneLine(PostalAddress a)
    {
        if (a.IsEmpty) return "";
        var (l1, l2) = TwoLineAddress(a);
        return JoinNonEmpty(", ", l1, l2);
    }

    private static string JoinNonEmpty(string sep, params string[] parts) =>
        string.Join(sep, parts.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()));
}
