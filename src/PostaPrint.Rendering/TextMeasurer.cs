using System.Collections.Concurrent;
using System.Windows;
using System.Windows.Media;

namespace PostaPrint.Rendering;

public interface ITextMeasurer
{
    /// <summary>Szöveg szélessége mm-ben (betűköz-korrekció nélkül, névleges előtolásokkal).</summary>
    double MeasureWidthMm(string text, FontSpec font);
    /// <summary>Felső kiterjedés (ascent) mm-ben.</summary>
    double AscentMm(FontSpec font);
    /// <summary>Alsó kiterjedés (descent) mm-ben.</summary>
    double DescentMm(FontSpec font);
}

/// <summary>
/// A betűtípusfájl metrikáiból mér (WPF GlyphTypeface). Ugyanezeket az előtolásokat használja a WPF-rajzoló,
/// így az előnézet és a nyomtatás tördelése azonos; a PDF a soronkénti pozíciókat kapja meg.
/// </summary>
public sealed class GlyphTextMeasurer : ITextMeasurer
{
    public static GlyphTextMeasurer Instance { get; } = new();

    private readonly ConcurrentDictionary<(string, bool, bool), GlyphTypeface> _faces = new();

    public GlyphTypeface GetGlyphTypeface(FontSpec font)
    {
        return _faces.GetOrAdd((font.Family, font.Bold, font.Italic), key =>
        {
            foreach (var family in new[] { key.Item1, "Arial", "Segoe UI" })
            {
                var tf = new Typeface(new FontFamily(family), key.Item3 ? FontStyles.Italic : FontStyles.Normal,
                    key.Item2 ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
                if (tf.TryGetGlyphTypeface(out var gt)) return gt;
            }
            throw new InvalidOperationException($"Nem található használható betűtípus: {key.Item1}");
        });
    }

    public (ushort[] Glyphs, double[] AdvancesEm) GetGlyphs(string text, GlyphTypeface gt)
    {
        var glyphs = new ushort[text.Length];
        var adv = new double[text.Length];
        var map = gt.CharacterToGlyphMap;
        for (var i = 0; i < text.Length; i++)
        {
            int cp = text[i];
            if (!map.TryGetValue(cp, out var g) && !map.TryGetValue('?', out g)) g = 0;
            glyphs[i] = g;
            adv[i] = gt.AdvanceWidths[g];
        }
        return (glyphs, adv);
    }

    public double MeasureWidthMm(string text, FontSpec font)
    {
        if (string.IsNullOrEmpty(text)) return 0;
        var gt = GetGlyphTypeface(font);
        var (_, adv) = GetGlyphs(text, gt);
        return adv.Sum() * font.SizeMm;
    }

    public double AscentMm(FontSpec font) => GetGlyphTypeface(font).Baseline * font.SizeMm;

    public double DescentMm(FontSpec font)
    {
        var gt = GetGlyphTypeface(font);
        return Math.Max(0.15, gt.Height - gt.Baseline) * font.SizeMm;
    }
}
