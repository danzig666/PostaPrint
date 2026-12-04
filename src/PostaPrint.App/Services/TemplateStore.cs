using PostaPrint.Core.Model;
using PostaPrint.Templates;

namespace PostaPrint.App.Services;

/// <summary>
/// Sablonok: a beépítettek a programkódból jönnek (egyetlen forrás), a felhasználóiak a
/// Sablonok/&lt;azonosító&gt;/template.json fájlokból. Beépített sablon „testreszabása” másolatot
/// készít (BasedOn), és a beállítás a beépített helyett azt használja – programfrissítés ezt nem írja felül.
/// </summary>
public sealed class TemplateStore(string templatesDirectory)
{
    public const string OverridesKey = "templateOverrides";
    private readonly Dictionary<string, DocumentTemplate> _builtIn = BuiltInTemplates.All().ToDictionary(t => t.Id);
    private Dictionary<string, DocumentTemplate>? _user;

    public string Root { get; } = templatesDirectory;

    /// <summary>Beépített azonosító → felhasználói sablon azonosító.</summary>
    public Dictionary<string, string> Overrides { get; set; } = new();

    public event EventHandler? Changed;

    public IReadOnlyCollection<DocumentTemplate> BuiltIn => _builtIn.Values;

    public IReadOnlyCollection<DocumentTemplate> User
    {
        get
        {
            _user ??= LoadUser();
            return _user.Values;
        }
    }

    public IEnumerable<DocumentTemplate> All => BuiltIn.Concat(User);

    private Dictionary<string, DocumentTemplate> LoadUser()
    {
        var d = new Dictionary<string, DocumentTemplate>();
        if (!Directory.Exists(Root)) return d;
        foreach (var f in Directory.EnumerateFiles(Root, "template.json", SearchOption.AllDirectories))
        {
            try
            {
                var t = TemplateSerializer.Load(f);
                t.BuiltIn = false;
                d[t.Id] = t;
            }
            catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException or InvalidDataException or NotSupportedException)
            {
                App.Log($"Sablon nem tölthető be: {f}: {ex.Message}");
            }
        }
        return d;
    }

    public void Reload()
    {
        _user = null;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public DocumentTemplate? Find(string id)
    {
        if (_builtIn.TryGetValue(id, out var b)) return b;
        _user ??= LoadUser();
        return _user.GetValueOrDefault(id);
    }

    /// <summary>A ténylegesen használandó sablon: feladói felülírás → globális felülírás → beépített.</summary>
    public DocumentTemplate Resolve(string builtInId, SenderProfile? sender = null)
    {
        if (sender != null && sender.TemplateOverrides.TryGetValue(builtInId, out var sid) && Find(sid) is { } st) return st;
        if (Overrides.TryGetValue(builtInId, out var gid) && Find(gid) is { } gt) return gt;
        return Find(builtInId) ?? throw new KeyNotFoundException($"Ismeretlen sablon: {builtInId}");
    }

    public string DirectoryOf(DocumentTemplate t) => t.BuiltIn ? Root : Path.Combine(Root, t.Id);

    public void Save(DocumentTemplate t)
    {
        if (t.BuiltIn) throw new InvalidOperationException("Beépített sablon nem írható felül; készítsen másolatot.");
        var dir = Path.Combine(Root, t.Id);
        Directory.CreateDirectory(dir);
        t.UpdatedAt = DateTime.Now;
        TemplateSerializer.Save(t, Path.Combine(dir, "template.json"));
        Reload();
    }

    /// <summary>Szerkeszthető másolat (beépítettből is). A háttérfájlokat is átmásolja.</summary>
    public DocumentTemplate Duplicate(DocumentTemplate source, string? name = null)
    {
        var copy = source.DeepClone();
        copy.Id = Guid.NewGuid().ToString("N");
        copy.BuiltIn = false;
        copy.BasedOn = source.BuiltIn ? source.Id : source.BasedOn;
        copy.Name = name ?? source.Name + " (saját)";
        var srcDir = DirectoryOf(source);
        var dstDir = Path.Combine(Root, copy.Id);
        Directory.CreateDirectory(dstDir);
        foreach (var page in copy.Pages)
        {
            if (page.Background is not { File.Length: > 0 } bg) continue;
            var src = TemplatePackage.ResolvePath(bg.File, srcDir);
            if (File.Exists(src) && !Path.IsPathRooted(bg.File))
            {
                var dst = Path.Combine(dstDir, bg.File);
                Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                File.Copy(src, dst, true);
            }
        }
        Save(copy);
        return copy;
    }

    public void Delete(DocumentTemplate t)
    {
        if (t.BuiltIn) throw new InvalidOperationException("Beépített sablon nem törölhető.");
        var dir = Path.Combine(Root, t.Id);
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        foreach (var k in Overrides.Where(kv => kv.Value == t.Id).Select(kv => kv.Key).ToList()) Overrides.Remove(k);
        Reload();
    }

    public DocumentTemplate Import(string packagePath)
    {
        var t = TemplatePackage.Import(packagePath, Root, newId: Find(PeekId(packagePath)) != null);
        Reload();
        return t;
    }

    private static string PeekId(string packagePath)
    {
        using var zip = System.IO.Compression.ZipFile.OpenRead(packagePath);
        var e = zip.GetEntry("template.json");
        if (e == null) return "";
        using var r = new StreamReader(e.Open());
        return TemplateSerializer.Deserialize(r.ReadToEnd()).Id;
    }

    public void Export(DocumentTemplate t, string packagePath) => TemplatePackage.Export(t, DirectoryOf(t), packagePath);

    // ------------------------------------------------------------ dokumentum → sablon

    public static string BuiltInIdFor(DocumentKind kind, Shipment s) => kind switch
    {
        DocumentKind.Envelope => BuiltInTemplates.EnvelopeId(EnvelopeCodeFor(s), s.EnvelopeOptions.Window),
        DocumentKind.PostingReceipt => BuiltInTemplates.PostingReceiptId,
        DocumentKind.InternationalReturnReceipt => BuiltInTemplates.Cn07Id,
        DocumentKind.WindowInsert => BuiltInTemplates.WindowInsertId,
        DocumentKind.Label => "builtin-label-70x36",
        _ => throw new NotSupportedException($"Nincs sablon ehhez: {kind}"),
    };

    private static string EnvelopeCodeFor(Shipment s) => EnvelopeSizes.Find(s.EnvelopeCode)?.Code ?? s.EnvelopeCode;

    /// <summary>Boríték-sablon: beépített méretre a kódból, egyedi méretre generálva.</summary>
    public DocumentTemplate EnvelopeFor(Shipment s)
    {
        var size = EnvelopeSizes.Resolve(s.EnvelopeCode) ?? EnvelopeSizes.Find("DL")!;
        if (size.IsCustom) return BuiltInTemplates.Envelope(size, s.EnvelopeOptions.Window);
        var id = BuiltInTemplates.EnvelopeId(size.Code, s.EnvelopeOptions.Window);
        return Find(id) != null ? Resolve(id, s.Sender) : BuiltInTemplates.Envelope(size, s.EnvelopeOptions.Window);
    }

    public DocumentTemplate For(DocumentKind kind, Shipment s) =>
        kind == DocumentKind.Envelope ? EnvelopeFor(s) : Resolve(BuiltInIdFor(kind, s), s.Sender);
}
