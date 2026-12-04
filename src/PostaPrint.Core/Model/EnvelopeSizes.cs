using PostaPrint.Core.Geometry;

namespace PostaPrint.Core.Model;

public sealed record EnvelopeSize(string Code, string DisplayName, double ShortSideMm, double LongSideMm, bool IsCustom = false)
{
    /// <summary>Fekvő (címzési) helyzet: szélesség = hosszabb oldal.</summary>
    public SizeMm Landscape => new(LongSideMm, ShortSideMm);
    public SizeMm Portrait => new(ShortSideMm, LongSideMm);
    public override string ToString() => $"{DisplayName} ({ShortSideMm:0.#} × {LongSideMm:0.#} mm)";
}

public static class EnvelopeSizes
{
    public static readonly IReadOnlyList<EnvelopeSize> BuiltIn = new[]
    {
        new EnvelopeSize("C7", "C7", 81, 114),
        new EnvelopeSize("C6", "C6 (LC/6)", 114, 162),
        new EnvelopeSize("C6/5", "C6/5", 114, 229),
        new EnvelopeSize("DL", "DL (LA/4)", 110, 220),
        new EnvelopeSize("C5", "C5 (LC/5)", 162, 229),
        new EnvelopeSize("C4", "C4 (LC/4)", 229, 324),
        new EnvelopeSize("C3", "C3", 324, 458),
        new EnvelopeSize("B6", "B6", 125, 176),
        new EnvelopeSize("B5", "B5", 176, 250),
        new EnvelopeSize("B4", "B4", 250, 353),
        new EnvelopeSize("Monarch", "Monarch", 98, 190),
        new EnvelopeSize("US10", "US #10", 105, 241),
    };

    public static EnvelopeSize? Find(string? code) =>
        BuiltIn.FirstOrDefault(e => string.Equals(e.Code, code?.Trim(), StringComparison.OrdinalIgnoreCase));

    public static EnvelopeSize Custom(double widthMm, double heightMm, string? name = null)
    {
        if (widthMm < 50 || heightMm < 50 || widthMm > 500 || heightMm > 500)
            throw new ArgumentOutOfRangeException(nameof(widthMm), "Egyedi boríték mérete 50 és 500 mm között lehet.");
        var s = Math.Min(widthMm, heightMm); var l = Math.Max(widthMm, heightMm);
        var code = FormattableString.Invariant($"EGYEDI_{s:0.#}x{l:0.#}");
        return new EnvelopeSize(code, name ?? FormattableString.Invariant($"Egyedi {s:0.#} × {l:0.#} mm"), s, l, true);
    }

    /// <summary>„EGYEDI_110x220” típusú kód visszafejtése.</summary>
    public static EnvelopeSize? Resolve(string? code)
    {
        var f = Find(code);
        if (f != null) return f;
        if (code != null && code.StartsWith("EGYEDI_", StringComparison.OrdinalIgnoreCase))
        {
            var p = code[7..].Split('x');
            if (p.Length == 2 &&
                double.TryParse(p[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var a) &&
                double.TryParse(p[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var b))
                return Custom(a, b);
        }
        return null;
    }

    /// <summary>Gépi feldolgozhatóság (Helyes címzés, 15. o.): hossz 125–324 mm, magasság 85–229 mm.</summary>
    public static IReadOnlyList<ValidationIssue> CheckPostalLimits(EnvelopeSize e)
    {
        var list = new List<ValidationIssue>();
        if (e.LongSideMm < 125 || e.ShortSideMm < 85)
            list.Add(new(Severity.Warning, $"A {e.DisplayName} boríték kisebb a gépi feldolgozható minimumnál (125 × 85 mm)."));
        if (e.LongSideMm > 324 || e.ShortSideMm > 229)
            list.Add(new(Severity.Warning, $"A {e.DisplayName} boríték nagyobb a gépi feldolgozható maximumnál (324 × 229 mm); nagyméretű küldeményként kezelendő."));
        if (e.LongSideMm > 229 || e.ShortSideMm > 162)
            list.Add(new(Severity.Info, "C5-nél nagyobb küldemény: a nagyméretű küldemények címzési szabályai érvényesek (Helyes címzés 1.2.4)."));
        return list;
    }

    public static bool IsLarge(SizeMm s) => Math.Max(s.Width, s.Height) > 229.5 || Math.Min(s.Width, s.Height) > 162.5;
}
