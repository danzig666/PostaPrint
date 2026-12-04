namespace PostaPrint.Rendering;

/// <summary>
/// Code 128 (B és C kódkészlet) kódoló. Csak importált, hivatalos azonosító megjelenítésére használható,
/// és csak akkor, ha a felhasználó rögzítette a postai jóváhagyást (bevizsgálás).
/// </summary>
public static class Code128
{
    private static readonly string[] Patterns =
    {
        "212222","222122","222221","121223","121322","131222","122213","122312","132212","221213",
        "221312","231212","112232","122132","122231","113222","123122","123221","223211","221132",
        "221231","213212","223112","312131","311222","321122","321221","312212","322112","322211",
        "212123","212321","232121","111323","131123","131321","112313","132113","132311","211313",
        "231113","231311","112133","112331","132131","113123","113321","133121","313121","211331",
        "231131","213113","213311","213131","311123","311321","331121","312113","312311","332111",
        "314111","221411","431111","111224","111422","121124","121421","141122","141221","112214",
        "112412","122114","122411","142112","142211","241211","221114","413111","241112","134111",
        "111242","121142","121241","114212","124112","124211","411212","421112","421211","212141",
        "214121","412121","111143","111341","131141","114113","114311","411113","411311","113141",
        "114131","311141","411131","211412","211214","211232","2331112",
    };

    private const int StartB = 104, StartC = 105, CodeB = 100, CodeC = 99, Stop = 106;

    /// <summary>Szimbólumértékek (start, adat, ellenőrző, stop).</summary>
    public static List<int> Encode(string data)
    {
        if (string.IsNullOrEmpty(data)) throw new ArgumentException("Üres adat.");
        foreach (var c in data)
            if (c < 32 || c > 126) throw new ArgumentException($"A Code 128 B nem kódolja ezt a karaktert: '{c}'.");

        var codes = new List<int>();
        var i = 0;
        var useC = DigitRun(data, 0) >= 4;
        codes.Add(useC ? StartC : StartB);
        while (i < data.Length)
        {
            if (useC)
            {
                if (DigitRun(data, i) >= 2)
                {
                    codes.Add((data[i] - '0') * 10 + (data[i + 1] - '0'));
                    i += 2;
                    continue;
                }
                codes.Add(CodeB);
                useC = false;
                continue;
            }
            var run = DigitRun(data, i);
            if (run >= 6 || (run >= 4 && i + run == data.Length))
            {
                // Páratlan hosszú számsornál az első számjegy még B-ben megy.
                if (run % 2 == 1) { codes.Add(data[i] - 32); i++; }
                codes.Add(CodeC);
                useC = true;
                continue;
            }
            codes.Add(data[i] - 32);
            i++;
        }
        var sum = codes[0];
        for (var k = 1; k < codes.Count; k++) sum += codes[k] * k;
        codes.Add(sum % 103);
        codes.Add(Stop);
        return codes;
    }

    private static int DigitRun(string s, int start)
    {
        var n = 0;
        while (start + n < s.Length && char.IsDigit(s[start + n])) n++;
        return n;
    }

    /// <summary>Modulok: igaz = sötét. Elöl-hátul 10 modulos csendes zónával.</summary>
    public static bool[] Modules(string data, int quietZone = 10)
    {
        var list = new List<bool>();
        for (var q = 0; q < quietZone; q++) list.Add(false);
        foreach (var code in Encode(data))
        {
            var p = Patterns[code];
            var dark = true;
            foreach (var ch in p)
            {
                for (var k = 0; k < ch - '0'; k++) list.Add(dark);
                dark = !dark;
            }
        }
        for (var q = 0; q < quietZone; q++) list.Add(false);
        return list.ToArray();
    }
}
