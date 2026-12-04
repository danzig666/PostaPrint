using PostaPrint.Core.Geometry;
using PostaPrint.Rendering;
using PostaPrint.Templates;

namespace PostaPrint.App.Services;

/// <summary>A hivatalos (Magyar Posta) PDF-nyomtatványok: letöltés a dokumentált URL-ről, importálás, geometriai ellenőrzés.</summary>
public sealed record OfficialForm(string Number, string Title, string FileName, string Url, int ExpectedPages, SizeMm ExpectedPage, SizeMm? ExpectedTrim, string TemplateId)
{
    public static IReadOnlyList<OfficialForm> All { get; } = new[]
    {
        new OfficialForm("3000220", "Könyvelt küldemény feladóvevénye", BuiltInTemplates.PostingReceiptFile, BuiltInTemplates.PostingReceiptUrl, 2,
            new SizeMm(297, 210), null, BuiltInTemplates.PostingReceiptId),
        new OfficialForm("3000400", "Nemzetközi tértivevény (CN 07)", BuiltInTemplates.Cn07File, BuiltInTemplates.Cn07Url, 1,
            new SizeMm(173, 125), new SizeMm(153.0, 105.8), BuiltInTemplates.Cn07Id),
    };

    public string LocalPath(string formsDirectory) => Path.Combine(formsDirectory, FileName);

    /// <summary>A programmal szállított nyomtatványok mappája (a build a posta.hu-ról tölti le).</summary>
    public static string BuiltInDirectory => Path.Combine(AppContext.BaseDirectory, "BeepitettNyomtatvanyok");

    public string BuiltInPath => Path.Combine(BuiltInDirectory, FileName);

    /// <summary>A használt példány: a felhasználó által letöltött/importált, ennek hiányában a beépített; egyik sem: null.</summary>
    public string? ResolvePath(string userFormsDirectory)
    {
        var user = LocalPath(userFormsDirectory);
        if (File.Exists(user)) return user;
        return File.Exists(BuiltInPath) ? BuiltInPath : null;
    }

    /// <summary>A fájl ellenőrzése: oldalszám, oldalméret, vágott méret. Eltérésnél a sablon helyzete nem garantált.</summary>
    public List<string> Verify(string path)
    {
        var problems = new List<string>();
        try
        {
            using (var fs = File.OpenRead(path))
            {
                var head = new byte[5];
                if (fs.Read(head, 0, 5) < 5 || System.Text.Encoding.ASCII.GetString(head) != "%PDF-") { problems.Add("A fájl nem PDF."); return problems; }
            }
            var pages = PdfPageInfo.PageCount(path);
            if (pages != ExpectedPages) problems.Add($"Oldalszám: {pages} (várt: {ExpectedPages}).");
            var size = PdfPageInfo.GetPageSizeMm(path, 0);
            if (!Near(size, ExpectedPage)) problems.Add($"Oldalméret: {size.Width:0.#} × {size.Height:0.#} mm (várt: {ExpectedPage.Width:0.#} × {ExpectedPage.Height:0.#} mm).");
            if (ExpectedTrim is { } trim)
            {
                var tb = PdfPageInfo.GetTrimBoxMm(path, 0);
                if (tb == null || !Near(new SizeMm(tb.Value.Width, tb.Value.Height), trim))
                    problems.Add($"Vágott méret (TrimBox): {(tb == null ? "nincs" : $"{tb.Value.Width:0.#} × {tb.Value.Height:0.#} mm")} (várt: {trim.Width:0.#} × {trim.Height:0.#} mm).");
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or PdfSharp.Pdf.IO.PdfReaderException or UnauthorizedAccessException)
        {
            problems.Add("A PDF nem olvasható: " + ex.Message);
        }
        return problems;
    }

    private static bool Near(SizeMm a, SizeMm b) => Math.Abs(a.Width - b.Width) < 1.0 && Math.Abs(a.Height - b.Height) < 1.0;

    /// <summary>Letöltés a Posta dokumentált URL-jéről (felhasználói kezdeményezésre). Ellenőrzés után cseréli a helyi fájlt.</summary>
    public async Task<List<string>> DownloadAsync(string formsDirectory, CancellationToken ct = default)
    {
        Directory.CreateDirectory(formsDirectory);
        var tmp = Path.Combine(formsDirectory, FileName + ".letoltes");
        using (var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) })
        {
            http.DefaultRequestHeaders.UserAgent.ParseAdd("PostaPrint/1.0");
            using var resp = await http.GetAsync(Url, HttpCompletionOption.ResponseHeadersRead, ct);
            resp.EnsureSuccessStatusCode();
            await using var fs = File.Create(tmp);
            await resp.Content.CopyToAsync(fs, ct);
        }
        var problems = Verify(tmp);
        if (problems.Count == 0 || problems.All(p => !p.StartsWith("A fájl nem PDF", StringComparison.Ordinal) && !p.StartsWith("A PDF nem olvasható", StringComparison.Ordinal)))
        {
            File.Move(tmp, LocalPath(formsDirectory), true);
            BackgroundRasterCache.Shared.Clear();
        }
        else File.Delete(tmp);
        return problems;
    }

    public List<string> Import(string source, string formsDirectory)
    {
        var problems = Verify(source);
        if (problems.Any(p => p.StartsWith("A fájl nem PDF", StringComparison.Ordinal) || p.StartsWith("A PDF nem olvasható", StringComparison.Ordinal))) return problems;
        Directory.CreateDirectory(formsDirectory);
        File.Copy(source, LocalPath(formsDirectory), true);
        BackgroundRasterCache.Shared.Clear();
        return problems;
    }
}
