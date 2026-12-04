using System.IO.Compression;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.Unicode;

namespace PostaPrint.Templates;

public static class TemplateSerializer
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };

    public static string Serialize(DocumentTemplate t) => JsonSerializer.Serialize(t, Options);

    public static DocumentTemplate Deserialize(string json)
    {
        var node = JsonNode.Parse(json) ?? throw new InvalidDataException("Üres sablonfájl.");
        Migrate(node);
        var t = node.Deserialize<DocumentTemplate>(Options) ?? throw new InvalidDataException("Érvénytelen sablon.");
        if (t.Pages.Count == 0) t.Pages.Add(new TemplatePage());
        if (t.WidthMm <= 0 || t.HeightMm <= 0) throw new InvalidDataException("A sablon mérete érvénytelen.");
        return t;
    }

    /// <summary>Régebbi sémaverziók átalakítása. Jelenleg csak az 1-es séma létezik.</summary>
    private static void Migrate(JsonNode node)
    {
        var v = node["schemaVersion"]?.GetValue<int>() ?? 0;
        if (v > DocumentTemplate.CurrentSchemaVersion)
            throw new InvalidDataException($"A sablon újabb programverzióval készült (séma: {v}).");
        if (v == 0)
        {
            // 0 = séma nélküli kézi JSON: egyetlen oldal elemeit fogadjuk el „elements” kulcson.
            if (node["elements"] is JsonArray els && node["pages"] == null)
            {
                node["pages"] = new JsonArray(new JsonObject { ["name"] = "Előlap", ["elements"] = els.DeepClone() });
                ((JsonObject)node).Remove("elements");
            }
            node["schemaVersion"] = 1;
        }
    }

    public static void Save(DocumentTemplate t, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, Serialize(t), new System.Text.UTF8Encoding(false));
        File.Move(tmp, path, true);
    }

    public static DocumentTemplate Load(string path) => Deserialize(File.ReadAllText(path));
}

/// <summary>
/// Önálló sablon-csomag (.ppsablon = ZIP): template.json + háttérfájlok + manifest.
/// A hivatalos postai PDF-ek csak akkor kerülnek a csomagba, ha a felhasználó ezt kéri.
/// </summary>
public static class TemplatePackage
{
    public const string Extension = ".ppsablon";

    public static void Export(DocumentTemplate t, string templateDirectory, string packagePath, bool includeBackgrounds = true)
    {
        var copy = t.DeepClone();
        if (File.Exists(packagePath)) File.Delete(packagePath);
        using var zip = ZipFile.Open(packagePath, ZipArchiveMode.Create);
        var added = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (includeBackgrounds)
        {
            foreach (var page in copy.Pages)
            {
                if (page.Background == null || string.IsNullOrEmpty(page.Background.File)) continue;
                var src = ResolvePath(page.Background.File, templateDirectory);
                if (!File.Exists(src)) continue;
                var entryName = "backgrounds/" + Path.GetFileName(src);
                if (added.Add(entryName)) zip.CreateEntryFromFile(src, entryName);
                page.Background.File = entryName;
            }
            foreach (var el in copy.AllElements.Where(e => e.Type == ElementType.Image && !string.IsNullOrEmpty(e.ImagePath)))
            {
                var src = ResolvePath(el.ImagePath, templateDirectory);
                if (!File.Exists(src)) continue;
                var entryName = "images/" + Path.GetFileName(src);
                if (added.Add(entryName)) zip.CreateEntryFromFile(src, entryName);
                el.ImagePath = entryName;
            }
        }
        var e = zip.CreateEntry("template.json");
        using (var w = new StreamWriter(e.Open(), new System.Text.UTF8Encoding(false)))
            w.Write(TemplateSerializer.Serialize(copy));
        var manifest = zip.CreateEntry("manifest.json");
        using (var w = new StreamWriter(manifest.Open(), new System.Text.UTF8Encoding(false)))
            w.Write(JsonSerializer.Serialize(new
            {
                format = "PostaPrint sablon-csomag",
                formatVersion = 1,
                templateId = copy.Id,
                name = copy.Name,
                version = copy.Version,
                schemaVersion = copy.SchemaVersion,
                widthMm = copy.WidthMm,
                heightMm = copy.HeightMm,
                sourceUrl = copy.Metadata.SourceUrl,
                officialFormVersion = copy.Metadata.OfficialFormVersion,
                lastVerified = copy.Metadata.LastVerified,
                exportedAt = DateTime.Now,
            }, TemplateSerializer.Options));
    }

    /// <summary>Csomag kicsomagolása a célkönyvtárba (sablononként külön alkönyvtár).</summary>
    public static DocumentTemplate Import(string packagePath, string templatesRoot, bool newId = false)
    {
        using var zip = ZipFile.OpenRead(packagePath);
        var entry = zip.GetEntry("template.json") ?? throw new InvalidDataException("A csomagban nincs template.json.");
        DocumentTemplate t;
        using (var r = new StreamReader(entry.Open())) t = TemplateSerializer.Deserialize(r.ReadToEnd());
        if (newId) t.Id = Guid.NewGuid().ToString("N");
        t.BuiltIn = false;
        var dir = Path.Combine(templatesRoot, t.Id);
        Directory.CreateDirectory(dir);
        foreach (var z in zip.Entries)
        {
            if (z.FullName == "template.json" || z.FullName == "manifest.json" || z.FullName.EndsWith('/')) continue;
            var target = Path.GetFullPath(Path.Combine(dir, z.FullName));
            if (!target.StartsWith(Path.GetFullPath(dir), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Érvénytelen fájlnév a csomagban.");
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            z.ExtractToFile(target, true);
        }
        TemplateSerializer.Save(t, Path.Combine(dir, "template.json"));
        return t;
    }

    public static string ResolvePath(string path, string templateDirectory) =>
        Path.IsPathRooted(path) ? path : Path.GetFullPath(Path.Combine(templateDirectory, path));
}
