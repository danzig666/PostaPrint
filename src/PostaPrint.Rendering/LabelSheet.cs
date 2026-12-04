using System.Text.Json.Serialization;
using PostaPrint.Core.Geometry;
using PostaPrint.Core.Model;

namespace PostaPrint.Rendering;

/// <summary>A4 (vagy egyéb) etikettív elrendezése. Minden érték mm-ben.</summary>
public sealed class LabelSheetSpec
{
    public string Name { get; set; } = "A4 – 3 × 8 (70 × 36 mm)";
    public double SheetWidth { get; set; } = 210;
    public double SheetHeight { get; set; } = 297;
    public int Columns { get; set; } = 3;
    public int Rows { get; set; } = 8;
    public double LabelWidth { get; set; } = 70;
    public double LabelHeight { get; set; } = 36;
    public double MarginLeft { get; set; }
    public double MarginTop { get; set; } = 4.5;
    public double GapX { get; set; }
    public double GapY { get; set; }
    /// <summary>Etikettek feltöltési sorrendje: soronként (igaz) vagy oszloponként.</summary>
    public bool RowMajor { get; set; } = true;

    [JsonIgnore] public int PerSheet => Math.Max(0, Columns) * Math.Max(0, Rows);
    [JsonIgnore] public SizeMm SheetSize => new(SheetWidth, SheetHeight);
    [JsonIgnore] public SizeMm LabelSize => new(LabelWidth, LabelHeight);

    public static IReadOnlyList<LabelSheetSpec> Presets { get; } = new[]
    {
        new LabelSheetSpec(),
        new LabelSheetSpec { Name = "A4 – 2 × 4 (105 × 74,25 mm)", Columns = 2, Rows = 4, LabelWidth = 105, LabelHeight = 74.25, MarginTop = 0 },
        new LabelSheetSpec { Name = "A4 – 3 × 7 (70 × 42,3 mm)", Columns = 3, Rows = 7, LabelWidth = 70, LabelHeight = 42.3, MarginTop = 0.5 },
        new LabelSheetSpec { Name = "A4 – 2 × 7 (99,1 × 38,1 mm)", Columns = 2, Rows = 7, LabelWidth = 99.1, LabelHeight = 38.1, MarginLeft = 4.65, MarginTop = 15.15, GapX = 2.5 },
    };

    public LabelSheetSpec Clone() => (LabelSheetSpec)MemberwiseClone();

    /// <summary>Az n-edik (0-tól) etikett helye a lapon.</summary>
    public RectMm SlotRect(int slot)
    {
        int col, row;
        if (RowMajor) { row = slot / Columns; col = slot % Columns; }
        else { col = slot / Rows; row = slot % Rows; }
        return new RectMm(MarginLeft + col * (LabelWidth + GapX), MarginTop + row * (LabelHeight + GapY), LabelWidth, LabelHeight);
    }

    public IReadOnlyList<ValidationIssue> Validate()
    {
        var list = new List<ValidationIssue>();
        if (Columns < 1 || Rows < 1) list.Add(new(Severity.Error, "Legalább egy sor és egy oszlop szükséges."));
        if (LabelWidth <= 0 || LabelHeight <= 0) list.Add(new(Severity.Error, "Az etikett mérete pozitív kell legyen."));
        if (list.Count > 0) return list;
        var right = MarginLeft + Columns * LabelWidth + (Columns - 1) * GapX;
        var bottom = MarginTop + Rows * LabelHeight + (Rows - 1) * GapY;
        if (right > SheetWidth + 0.05) list.Add(new(Severity.Error, $"Az etikettek szélessége ({right:0.#} mm) nagyobb a lapnál ({SheetWidth:0.#} mm)."));
        if (bottom > SheetHeight + 0.05) list.Add(new(Severity.Error, $"Az etikettek magassága ({bottom:0.#} mm) nagyobb a lapnál ({SheetHeight:0.#} mm)."));
        if (MarginLeft < 3 || MarginTop < 3 || SheetWidth - right < 3 || SheetHeight - bottom < 3)
            list.Add(new(Severity.Warning, "Az etikettek a lap szélétől 3 mm-en belül vannak: a nyomtató ott nem feltétlenül nyomtat."));
        return list;
    }
}

/// <summary>
/// Etikett-oldalak lapokra helyezése. A már elrendezett etikettek (mm-es megjelenítési listák)
/// eltolással kerülnek a lapra, így az etikett tartalma ugyanaz, mint egyedi nyomtatásnál.
/// </summary>
public static class LabelSheetComposer
{
    /// <param name="startSlot">Az első lapon ennyi (már felhasznált) etikett kimarad.</param>
    /// <param name="drawOutlines">Etikettkörvonalak segédvonalként (csak előnézet, nem nyomtatódik).</param>
    public static List<RenderedPage> Compose(LabelSheetSpec spec, IReadOnlyList<RenderedPage> labels, int startSlot = 0, bool drawOutlines = true)
    {
        var pages = new List<RenderedPage>();
        if (spec.PerSheet == 0) return pages;
        startSlot = Math.Clamp(startSlot, 0, spec.PerSheet - 1);
        RenderedPage? sheet = null;
        var slot = startSlot;
        foreach (var label in labels)
        {
            if (sheet == null || slot >= spec.PerSheet)
            {
                if (sheet != null) slot = 0;
                sheet = NewSheet(spec, pages.Count + 1, drawOutlines, pages.Count == 0 ? startSlot : 0);
                pages.Add(sheet);
            }
            var r = spec.SlotRect(slot);
            var move = Affine.Translation(r.X, r.Y);
            foreach (var item in label.Items)
                sheet.Items.Add(item with { Transform = item.Transform.Then(move) });
            foreach (var issue in label.Issues) sheet.Issues.Add(issue);
            foreach (var (id, b) in label.ElementBounds)
                sheet.ElementBounds[$"{slot}:{id}"] = move.TransformBounds(b);
            slot++;
        }
        return pages;
    }

    private static RenderedPage NewSheet(LabelSheetSpec spec, int n, bool outlines, int usedSlots)
    {
        var p = new RenderedPage { Name = $"Etikettív {n}", Size = spec.SheetSize };
        if (!outlines) return p;
        for (var i = 0; i < spec.PerSheet; i++)
        {
            p.Items.Add(new RectPrimitive
            {
                Rect = spec.SlotRect(i), StrokeMm = 0.15, StrokeColor = i < usedSlots ? "#C0392B" : "#7F8C8D",
                FillColor = i < usedSlots ? "#33C0392B" : "", Dashed = true, IsGuide = true, Printable = false,
            });
        }
        return p;
    }
}
