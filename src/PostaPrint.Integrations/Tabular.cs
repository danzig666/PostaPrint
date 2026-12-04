using System.Text;
using ClosedXML.Excel;

namespace PostaPrint.Integrations;

/// <summary>Táblázatos adat: fejléc + sorok (szövegként).</summary>
public sealed class TabularData
{
    public List<string> Headers { get; } = new();
    public List<string[]> Rows { get; } = new();
    public string SourceDescription { get; set; } = "";

    public string Cell(int row, int col) => col >= 0 && col < Rows[row].Length ? Rows[row][col] : "";
}

public static class CsvReader
{
    static CsvReader() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    /// <summary>
    /// CSV beolvasása RFC 4180 szerint, elválasztó- és kódolásfelismeréssel
    /// (UTF-8 BOM-mal vagy anélkül, illetve Windows-1250 – a magyar Excel alapértelmezése).
    /// </summary>
    public static TabularData Read(string path, char? delimiter = null, Encoding? encoding = null, bool hasHeader = true)
    {
        var bytes = File.ReadAllBytes(path);
        var text = Decode(bytes, encoding);
        var t = Parse(text, delimiter, hasHeader);
        t.SourceDescription = Path.GetFileName(path);
        return t;
    }

    public static string Decode(byte[] bytes, Encoding? encoding = null)
    {
        if (encoding != null) return encoding.GetString(bytes);
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE) return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2);
        try
        {
            return new UTF8Encoding(false, true).GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return Encoding.GetEncoding(1250).GetString(bytes);
        }
    }

    public static char DetectDelimiter(string text)
    {
        var firstLines = text.Split('\n').Take(5).ToArray();
        var candidates = new[] { ';', ',', '\t', '|' };
        return candidates.OrderByDescending(c => firstLines.Sum(l => CountOutsideQuotes(l, c)))
            .ThenBy(c => Array.IndexOf(candidates, c)).First();
    }

    private static int CountOutsideQuotes(string line, char c)
    {
        var n = 0; var q = false;
        foreach (var ch in line)
        {
            if (ch == '"') q = !q;
            else if (ch == c && !q) n++;
        }
        return n;
    }

    public static TabularData Parse(string text, char? delimiter = null, bool hasHeader = true)
    {
        var d = delimiter ?? DetectDelimiter(text);
        var rows = new List<string[]>();
        var row = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                    else inQuotes = false;
                }
                else field.Append(c);
                continue;
            }
            if (c == '"' && field.Length == 0) { inQuotes = true; continue; }
            if (c == d) { row.Add(field.ToString()); field.Clear(); continue; }
            if (c == '\r') continue;
            if (c == '\n')
            {
                row.Add(field.ToString()); field.Clear();
                if (row.Count > 1 || row[0].Length > 0) rows.Add(row.ToArray());
                row.Clear();
                continue;
            }
            field.Append(c);
        }
        if (field.Length > 0 || row.Count > 0)
        {
            row.Add(field.ToString());
            if (row.Count > 1 || row[0].Length > 0) rows.Add(row.ToArray());
        }
        var t = new TabularData();
        if (rows.Count == 0) return t;
        if (hasHeader)
        {
            t.Headers.AddRange(rows[0].Select((h, i) => string.IsNullOrWhiteSpace(h) ? $"Oszlop {i + 1}" : h.Trim()));
            t.Rows.AddRange(rows.Skip(1));
        }
        else
        {
            var n = rows.Max(r => r.Length);
            for (var i = 0; i < n; i++) t.Headers.Add($"Oszlop {i + 1}");
            t.Rows.AddRange(rows);
        }
        return t;
    }

    public static void Write(string path, IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<string>> rows, char delimiter = ';')
    {
        var sb = new StringBuilder();
        string Esc(string s) => s.IndexOfAny(new[] { delimiter, '"', '\n', '\r' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        sb.AppendLine(string.Join(delimiter, headers.Select(Esc)));
        foreach (var r in rows) sb.AppendLine(string.Join(delimiter, r.Select(x => Esc(x ?? ""))));
        // UTF-8 BOM-mal, hogy az Excel helyesen nyissa meg az ékezeteket.
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
    }
}

public static class XlsxIo
{
    public static IReadOnlyList<string> SheetNames(string path)
    {
        using var wb = new XLWorkbook(path);
        return wb.Worksheets.Select(w => w.Name).ToList();
    }

    public static TabularData Read(string path, string? sheetName = null, bool hasHeader = true)
    {
        using var wb = new XLWorkbook(path);
        var ws = sheetName == null ? wb.Worksheets.First() : wb.Worksheet(sheetName);
        var range = ws.RangeUsed();
        var t = new TabularData { SourceDescription = $"{Path.GetFileName(path)} – {ws.Name}" };
        if (range == null) return t;
        var firstRow = range.FirstRow().RowNumber();
        var lastRow = range.LastRow().RowNumber();
        var firstCol = range.FirstColumn().ColumnNumber();
        var lastCol = range.LastColumn().ColumnNumber();
        var start = firstRow;
        if (hasHeader)
        {
            for (var c = firstCol; c <= lastCol; c++)
            {
                var h = ws.Cell(firstRow, c).GetFormattedString().Trim();
                t.Headers.Add(h.Length == 0 ? $"Oszlop {c - firstCol + 1}" : h);
            }
            start++;
        }
        else
        {
            for (var c = firstCol; c <= lastCol; c++) t.Headers.Add($"Oszlop {c - firstCol + 1}");
        }
        for (var r = start; r <= lastRow; r++)
        {
            var vals = new string[lastCol - firstCol + 1];
            var any = false;
            for (var c = firstCol; c <= lastCol; c++)
            {
                var cell = ws.Cell(r, c);
                var v = cell.DataType == XLDataType.Number ? cell.GetValue<double>().ToString("0.##########", System.Globalization.CultureInfo.InvariantCulture) : cell.GetFormattedString();
                vals[c - firstCol] = v.Trim();
                any |= v.Trim().Length > 0;
            }
            if (any) t.Rows.Add(vals);
        }
        return t;
    }

    public static void Write(string path, string sheetName, IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<string>> rows)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add(sheetName.Length > 31 ? sheetName[..31] : sheetName);
        for (var c = 0; c < headers.Count; c++)
        {
            ws.Cell(1, c + 1).Value = headers[c];
            ws.Cell(1, c + 1).Style.Font.Bold = true;
        }
        var r = 2;
        foreach (var row in rows)
        {
            for (var c = 0; c < row.Count; c++)
            {
                // Szövegként írjuk (irányítószám, házszám vezető nullái, azonosítók ne alakuljanak számmá).
                ws.Cell(r, c + 1).SetValue(row[c] ?? "");
                ws.Cell(r, c + 1).Style.NumberFormat.Format = "@";
            }
            r++;
        }
        ws.SheetView.FreezeRows(1);
        ws.Columns().AdjustToContents(1, Math.Min(r, 200));
        wb.SaveAs(path);
    }

    public static TabularData ReadAny(string path, string? sheet = null, bool hasHeader = true) =>
        Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".xlsx" or ".xlsm" => Read(path, sheet, hasHeader),
            ".csv" or ".txt" or ".tsv" => CsvReader.Read(path, hasHeader: hasHeader),
            _ => throw new NotSupportedException($"Nem támogatott fájltípus: {Path.GetExtension(path)} (CSV vagy XLSX szükséges)."),
        };
}
