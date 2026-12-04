using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using PostaPrint.App.Controls;
using PostaPrint.App.Services;
using PostaPrint.App.ViewModels;
using PostaPrint.Core.Geometry;
using PostaPrint.Core.Model;
using PostaPrint.Rendering;
using PostaPrint.Templates;

namespace PostaPrint.App.Views;

public sealed record TemplateListItem(DocumentTemplate Template, bool IsOverride)
{
    public string Title => (Template.BuiltIn ? "" : "✎ ") + Template.Name;
    public string Subtitle => $"{Template.Size.Width:0.##} × {Template.Size.Height:0.##} mm • {(Template.BuiltIn ? "beépített" : "saját")}{(IsOverride ? " • használatban a beépített helyett" : "")}{(Template.Metadata.NeedsVerification ? " • ellenőrizendő" : "")}";
}

public sealed record ElementItem(TemplateElement Element)
{
    public string Display => $"{(Element.Locked ? "🔒 " : "")}{(Element.Visible ? "" : "(rejtett) ")}{(Element.Name.Length > 0 ? Element.Name : Element.Type.ToString())} – {ElementTypeName(Element.Type)}";

    public static string ElementTypeName(ElementType t) => t switch
    {
        ElementType.StaticText => "statikus szöveg",
        ElementType.FieldText => "adatmező",
        ElementType.MultilineText => "többsoros mező",
        ElementType.CheckBox => "jelölőnégyzet",
        ElementType.Mark => "X / pipa jel",
        ElementType.Line => "vonal",
        ElementType.Rectangle => "téglalap",
        ElementType.Image => "kép",
        ElementType.Logo => "logó",
        ElementType.TrackingId => "küldeményazonosító",
        ElementType.Barcode => "vonalkód",
        _ => t.ToString(),
    };
}

/// <summary>
/// Vizuális sablonszerkesztő: elemek mm-pontos elhelyezése (egérrel, nyilakkal, számokkal), tulajdonságok,
/// háttérkép/PDF (kivágás, forgatás, ferdeség, méretarány, átlátszóság), visszavonás, sablon-csomagok.
/// Beépített sablon csak másolatként menthető; a programfrissítés a saját sablonokat nem írja felül.
/// </summary>
public partial class TemplateEditorPage : UserControl, IPage, IUnsavedChanges
{
    private static readonly CultureInfo Hu = CultureInfo.GetCultureInfo("hu-HU");
    private DocumentTemplate? _t;
    private int _page;
    private readonly List<string> _undo = new();
    private readonly List<string> _redo = new();
    private List<TemplateElement> _clipboard = new();
    private bool _dirty;
    private bool _syncing;

    public TemplateEditorPage()
    {
        InitializeComponent();
        Preview.EditMode = true;
        Preview.PageView.SelectionChanged += (_, e) => SyncSelectionFromCanvas(e.Ids);
        Preview.PageView.ElementsMoved += (_, e) => MoveElements(e.Ids, e.DxMm, e.DyMm);
        SnapBox.ItemsSource = new[] { "ki", "0,1 mm", "0,5 mm", "1 mm", "5 mm" };
        SnapBox.SelectedIndex = 2;
        PreviewKeyDown += Editor_PreviewKeyDown;
        App.Services.Templates.Changed += (_, _) => Dispatcher.BeginInvoke(() => LoadList(_t?.Id));
    }

    public bool HasUnsavedChanges => _dirty;
    public string UnsavedDescription => $"Sablonszerkesztő: a(z) „{_t?.Name}” sablon módosításai nincsenek mentve.";

    void IPage.OnShown() => LoadList(_t?.Id);
    bool IPage.Save() { Save_Click(this, new RoutedEventArgs()); return true; }
    bool IPage.Undo() { Undo(); return true; }
    bool IPage.Redo() { Redo(); return true; }

    // ------------------------------------------------------------------ lista

    private void LoadList(string? select)
    {
        var store = App.Services.Templates;
        var items = store.BuiltIn.OrderBy(t => t.Kind).ThenBy(t => t.Name).Select(t => new TemplateListItem(t, false))
            .Concat(store.User.OrderBy(t => t.Name).Select(t => new TemplateListItem(t, store.Overrides.ContainsValue(t.Id))))
            .ToList();
        _syncing = true;
        TemplateList.ItemsSource = items;
        TemplateList.SelectedItem = items.FirstOrDefault(i => i.Template.Id == select);
        _syncing = false;
        if (TemplateList.SelectedItem == null && _t == null && items.Count > 0) TemplateList.SelectedIndex = items.FindIndex(i => i.Template.Kind == DocumentKind.Envelope);
    }

    private void TemplateList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing || TemplateList.SelectedItem is not TemplateListItem item) return;
        if (_t != null && _t.Id == item.Template.Id) return;
        if (_dirty && MessageBox.Show(Window.GetWindow(this), "A jelenlegi sablon módosításai elvesznek. Folytatja?", "Sablonszerkesztő",
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
        {
            _syncing = true;
            TemplateList.SelectedItem = (TemplateList.ItemsSource as IEnumerable<TemplateListItem>)?.FirstOrDefault(i => i.Template.Id == _t?.Id);
            _syncing = false;
            return;
        }
        Open(item.Template);
    }

    private void Open(DocumentTemplate t)
    {
        _t = t.DeepClone();
        _t.BuiltIn = t.BuiltIn;
        _page = 0;
        _undo.Clear(); _redo.Clear();
        _dirty = false;
        PageBox.ItemsSource = _t.Pages.Select((p, i) => $"{i + 1}. {p.Name}").ToList();
        PageBox.SelectedIndex = 0;
        Preview.PageView.SetSelection(0, Array.Empty<string>());
        Relayout();
        ShowProperties();
        StatusText.Text = t.BuiltIn ? "Beépített sablon: a módosítások mentéskor saját másolatba kerülnek." : $"Saját sablon ({App.Services.Templates.DirectoryOf(t)})";
        var formId = string.IsNullOrEmpty(t.BasedOn) ? t.Id : t.BasedOn;
        if (OfficialForm.All.FirstOrDefault(f => f.TemplateId == formId) is { } form && form.ResolvePath(OfficialFormsUi.Directory) == null)
            StatusText.Text += $"   •   A {form.Number} hivatalos nyomtatvány nincs letöltve, ezért a háttér nem látszik (Postai nyomtatványok → Frissítés a posta.hu-ról).";
    }

    private string Dir => _t == null ? App.Services.Templates.Root : _t.BuiltIn ? App.Services.Templates.Root : Path.Combine(App.Services.Templates.Root, _t.Id);

    private TemplatePage? Page => _t == null || _t.Pages.Count == 0 ? null : _t.Pages[Math.Clamp(_page, 0, _t.Pages.Count - 1)];

    // ------------------------------------------------------------------ rajzolás

    private void Relayout()
    {
        if (_t == null || Page == null) { Preview.Pages = null; return; }
        var data = App.Services.Documents.DataFor(SampleData.Shipment());
        data.SetFlag("option.barcodeAllowed", true);
        var options = new LayoutOptions
        {
            Layers = RenderLayers.Preview | RenderLayers.NonPrintable,
            TemplateDirectory = Dir,
            OfficialFormsDirectory = App.Services.Paths.OfficialFormsDirectory,
            BuiltInFormsDirectory = OfficialForm.BuiltInDirectory,
        };
        var page = LayoutEngine.Default.LayoutPage(_t, Page, data, options);
        // Feltételhez kötött (rejtett) elemek is kijelölhetők legyenek: határuk hozzáadása.
        foreach (var e in Page.Elements.Where(e => !page.ElementBounds.ContainsKey(e.Id)))
            page.ElementBounds[e.Id] = e.Bounds;
        Preview.Pages = new[] { page };
        var issues = page.Issues.Where(i => i.Severity >= Severity.Warning).Select(i => i.ToString()).ToList();
        Preview.Extra = issues.Count > 0 ? "   •   " + string.Join("; ", issues.Take(3)) : "";
        var keep = ElementList.SelectedItems.OfType<ElementItem>().Select(i => i.Element.Id).ToHashSet();
        _syncing = true;
        var items = Page.Elements.OrderByDescending(e => e.ZIndex).ThenBy(e => e.Name).Select(e => new ElementItem(e)).ToList();
        ElementList.ItemsSource = items;
        foreach (var i in items.Where(i => keep.Contains(i.Element.Id))) ElementList.SelectedItems.Add(i);
        _syncing = false;
    }

    private void Changed(bool relayout = true)
    {
        _dirty = true;
        if (relayout) Relayout();
    }

    // ------------------------------------------------------------------ visszavonás

    private void Snapshot()
    {
        if (_t == null) return;
        _undo.Add(TemplateSerializer.Serialize(_t));
        if (_undo.Count > 100) _undo.RemoveAt(0);
        _redo.Clear();
    }

    private void Restore(string json)
    {
        var builtIn = _t!.BuiltIn;
        _t = TemplateSerializer.Deserialize(json);
        _t.BuiltIn = builtIn;
        _dirty = true;
        Relayout();
        ShowProperties();
    }

    private void Undo()
    {
        if (_t == null || _undo.Count == 0) return;
        _redo.Add(TemplateSerializer.Serialize(_t));
        var json = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        Restore(json);
    }

    private void Redo()
    {
        if (_t == null || _redo.Count == 0) return;
        _undo.Add(TemplateSerializer.Serialize(_t));
        var json = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        Restore(json);
    }

    private void Undo_Click(object sender, RoutedEventArgs e) => Undo();
    private void Redo_Click(object sender, RoutedEventArgs e) => Redo();

    // ------------------------------------------------------------------ kijelölés, mozgatás

    private List<TemplateElement> SelectedElements =>
        Page == null ? new() : Preview.PageView.SelectedIds.Select(id => Page.Elements.FirstOrDefault(e => e.Id == id)).OfType<TemplateElement>().ToList();

    private void SyncSelectionFromCanvas(IReadOnlyList<string> ids)
    {
        _syncing = true;
        ElementList.SelectedItems.Clear();
        foreach (var item in ElementList.Items.OfType<ElementItem>().Where(i => ids.Contains(i.Element.Id))) ElementList.SelectedItems.Add(item);
        _syncing = false;
        ShowProperties();
    }

    private void ElementList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_syncing) return;
        Preview.PageView.SetSelection(0, ElementList.SelectedItems.OfType<ElementItem>().Select(i => i.Element.Id));
        ShowProperties();
    }

    private void MoveElements(IReadOnlyList<string> ids, double dx, double dy)
    {
        if (Page == null) return;
        var targets = Page.Elements.Where(e => ids.Contains(e.Id) && !e.Locked).ToList();
        if (targets.Count == 0) { StatusText.Text = "A kijelölt elem zárolt."; return; }
        Snapshot();
        foreach (var e in targets)
        {
            e.X = Units.RoundTenth(e.X + dx);
            e.Y = Units.RoundTenth(e.Y + dy);
        }
        Changed();
        ShowProperties();
    }

    private void Editor_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.FocusedElement is TextBox) return;
        var step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 1.0 : 0.1;
        var ids = Preview.PageView.SelectedIds.ToList();
        switch (e.Key)
        {
            case Key.Left when ids.Count > 0: MoveElements(ids, -step, 0); e.Handled = true; break;
            case Key.Right when ids.Count > 0: MoveElements(ids, step, 0); e.Handled = true; break;
            case Key.Up when ids.Count > 0: MoveElements(ids, 0, -step); e.Handled = true; break;
            case Key.Down when ids.Count > 0: MoveElements(ids, 0, step); e.Handled = true; break;
            case Key.Delete when ids.Count > 0: DeleteElement_Click(this, e); e.Handled = true; break;
            case Key.C when Keyboard.Modifiers == ModifierKeys.Control: Copy_Click(this, e); e.Handled = true; break;
            case Key.V when Keyboard.Modifiers == ModifierKeys.Control: Paste_Click(this, e); e.Handled = true; break;
            case Key.D when Keyboard.Modifiers == ModifierKeys.Control: DuplicateElement_Click(this, e); e.Handled = true; break;
        }
    }

    private void SnapBox_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        Preview.PageView.SnapMm = SnapBox.SelectedIndex switch { 0 => 0, 1 => 0.1, 2 => 0.5, 3 => 1, _ => 5 };

    private void PageBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (PageBox.SelectedIndex < 0) return;
        _page = PageBox.SelectedIndex;
        Preview.PageView.SetSelection(0, Array.Empty<string>());
        Relayout();
        ShowProperties();
    }

    // ------------------------------------------------------------------ tulajdonságok

    private PropertyRow Row(string label, PropertyKind kind, Func<object?> get, Action<object?> set, System.Collections.IEnumerable? options = null, string hint = "")
    {
        var r = new PropertyRow(label, kind, get, v => { Snapshot(); set(v); }, options, hint) { OnChanged = () => Changed() };
        return r;
    }

    private static List<Choice<T>> EnumChoices<T>(Func<T, string> name) where T : struct, Enum => Enum.GetValues<T>().Select(v => new Choice<T>(v, name(v))).ToList();

    private void ShowProperties()
    {
        if (_t == null) { Props.ItemsSource = null; return; }
        var sel = SelectedElements;
        var rows = new List<PropertyRow>();
        if (sel.Count == 0)
        {
            PropsTitle.Text = "Sablon és háttér";
            BackgroundTools.Visibility = Visibility.Visible;
            var t = _t;
            rows.Add(Row("Név", PropertyKind.Text, () => t.Name, v => t.Name = (string)v!));
            rows.Add(Row("Verzió", PropertyKind.Text, () => t.Version, v => t.Version = (string)v!));
            rows.Add(Row("Szélesség (mm)", PropertyKind.Number, () => t.WidthMm, v => t.WidthMm = Positive((double)v!)));
            rows.Add(Row("Magasság (mm)", PropertyKind.Number, () => t.HeightMm, v => t.HeightMm = Positive((double)v!)));
            rows.Add(Row("Leírás", PropertyKind.Multiline, () => t.Description, v => t.Description = (string)v!));
            rows.Add(PropertyRow.Header("Forrás és ellenőrzés"));
            rows.Add(Row("Forrás URL", PropertyKind.Text, () => t.Metadata.SourceUrl, v => t.Metadata.SourceUrl = (string)v!));
            rows.Add(Row("Nyomtatványszám", PropertyKind.Text, () => t.Metadata.OfficialFormNumber, v => t.Metadata.OfficialFormNumber = (string)v!));
            rows.Add(Row("Nyomtatvány verzió", PropertyKind.Text, () => t.Metadata.OfficialFormVersion, v => t.Metadata.OfficialFormVersion = (string)v!));
            rows.Add(Row("Utolsó ellenőrzés", PropertyKind.Text, () => t.Metadata.LastVerified?.ToString("yyyy.MM.dd") ?? "",
                v => t.Metadata.LastVerified = DateTime.TryParseExact(((string)v!).Trim().TrimEnd('.'), "yyyy.MM.dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null));
            rows.Add(Row("Ellenőrizendő", PropertyKind.Bool, () => t.Metadata.NeedsVerification, v => t.Metadata.NeedsVerification = (bool)v!));
            if (Page?.Background is { } bg)
            {
                rows.Add(PropertyRow.Header($"Háttér: {bg.File}"));
                rows.Add(Row("PDF oldal (0-tól)", PropertyKind.Integer, () => bg.PageIndex, v => bg.PageIndex = Math.Max(0, (int)v!)));
                rows.Add(Row("Kivágás X (mm)", PropertyKind.Number, () => bg.CropX, v => bg.CropX = (double)v!));
                rows.Add(Row("Kivágás Y (mm)", PropertyKind.Number, () => bg.CropY, v => bg.CropY = (double)v!));
                if (!bg.IsPdf)
                {
                    rows.Add(Row("Kép szélessége (mm)", PropertyKind.Number, () => bg.SourceWidthMm, v => bg.SourceWidthMm = Positive((double)v!), hint: "A beolvasott kép valós szélessége"));
                    rows.Add(Row("Kép magassága (mm)", PropertyKind.Number, () => bg.SourceHeightMm, v => bg.SourceHeightMm = Positive((double)v!)));
                }
                rows.Add(Row("Méretarány", PropertyKind.Number, () => bg.Scale, v => bg.Scale = Positive((double)v!)));
                rows.Add(Row("Forgatás", PropertyKind.Choice, () => bg.RotationDeg, v => bg.RotationDeg = (int)v!,
                    new[] { 0, 90, 180, 270 }.Select(d => new Choice<int>(d, $"{d}°")).ToList()));
                rows.Add(Row("Ferdeség (°)", PropertyKind.Number, () => bg.SkewDeg, v => bg.SkewDeg = Math.Clamp((double)v!, -10, 10), hint: "Kis szögű elforgatás beolvasott képhez (perspektíva-korrekció nincs)"));
                rows.Add(Row("Átlátszatlanság (0–1)", PropertyKind.Number, () => bg.Opacity, v => bg.Opacity = Math.Clamp((double)v!, 0.05, 1)));
            }
        }
        else
        {
            BackgroundTools.Visibility = Visibility.Collapsed;
            var e = sel[0];
            PropsTitle.Text = sel.Count == 1 ? $"Elem: {e.Name}" : $"{sel.Count} elem kijelölve (az első szerkeszthető)";
            rows.Add(Row("Név", PropertyKind.Text, () => e.Name, v => e.Name = (string)v!));
            rows.Add(Row("Típus", PropertyKind.Choice, () => e.Type, v => e.Type = (ElementType)v!, EnumChoices<ElementType>(ElementItem.ElementTypeName)));
            rows.Add(PropertyRow.Header("Hely és méret (mm)"));
            rows.Add(Row("X", PropertyKind.Number, () => e.X, v => e.X = Units.RoundTenth((double)v!)));
            rows.Add(Row("Y", PropertyKind.Number, () => e.Y, v => e.Y = Units.RoundTenth((double)v!)));
            rows.Add(Row("Szélesség", PropertyKind.Number, () => e.Width, v => e.Width = Units.RoundTenth((double)v!)));
            rows.Add(Row("Magasság", PropertyKind.Number, () => e.Height, v => e.Height = Units.RoundTenth((double)v!)));
            rows.Add(Row("Forgatás (°)", PropertyKind.Number, () => e.Rotation, v => e.Rotation = (double)v!));
            rows.Add(PropertyRow.Header("Tartalom"));
            if (e.Type is ElementType.StaticText)
                rows.Add(Row("Szöveg", PropertyKind.Multiline, () => e.Text, v => e.Text = (string)v!, hint: "Helyőrzők: {recipient.name}, {date} …"));
            if (e.Type is ElementType.FieldText or ElementType.MultilineText or ElementType.CheckBox or ElementType.TrackingId or ElementType.Barcode or ElementType.Logo)
                rows.Add(Row("Adatmező", PropertyKind.Choice, () => e.Binding, v => e.Binding = (string)v!,
                    FieldCatalog.All.Select(f => new Choice<string>(f.Key, $"{f.Label} ({f.Key})")).Prepend(new Choice<string>("", "–")).ToList()));
            if (e.Type is ElementType.FieldText or ElementType.MultilineText)
                rows.Add(Row("Szöveg (ha nincs mező)", PropertyKind.Text, () => e.Text, v => e.Text = (string)v!));
            if (e.Type is ElementType.StaticText or ElementType.FieldText or ElementType.MultilineText or ElementType.TrackingId)
            {
                rows.Add(PropertyRow.Header("Betű és tördelés"));
                rows.Add(Row("Betűtípus", PropertyKind.EditableChoice, () => e.FontFamily, v => e.FontFamily = (string)v!,
                    new[] { "Arial", "Segoe UI", "Calibri", "Times New Roman", "Consolas", "Verdana" }));
                rows.Add(Row("Méret (pt)", PropertyKind.Number, () => e.FontSize, v => e.FontSize = Math.Clamp((double)v!, 3, 72)));
                rows.Add(Row("Legkisebb méret (pt)", PropertyKind.Number, () => e.MinFontSize, v => e.MinFontSize = Math.Max(0, (double)v!), hint: "Kicsinyítés hosszú szövegnél; 0 = nincs"));
                rows.Add(Row("Félkövér", PropertyKind.Bool, () => e.Bold, v => e.Bold = (bool)v!));
                rows.Add(Row("Dőlt", PropertyKind.Bool, () => e.Italic, v => e.Italic = (bool)v!));
                rows.Add(Row("Szín", PropertyKind.Text, () => e.Color, v => e.Color = (string)v!, hint: "#RRGGBB"));
                rows.Add(Row("Vízszintes igazítás", PropertyKind.Choice, () => e.Align, v => e.Align = (TextAlign)v!,
                    EnumChoices<TextAlign>(a => a switch { TextAlign.Left => "balra", TextAlign.Center => "középre", _ => "jobbra" })));
                rows.Add(Row("Függőleges igazítás", PropertyKind.Choice, () => e.VAlign, v => e.VAlign = (VerticalAlign)v!,
                    EnumChoices<VerticalAlign>(a => a switch { VerticalAlign.Top => "fent", VerticalAlign.Center => "középen", _ => "lent" })));
                rows.Add(Row("Sortávolság", PropertyKind.Number, () => e.LineSpacing, v => e.LineSpacing = Math.Clamp((double)v!, 0.8, 3)));
                rows.Add(Row("Max. sorok (0 = korlátlan)", PropertyKind.Integer, () => e.MaxLines, v => e.MaxLines = Math.Max(0, (int)v!)));
                rows.Add(Row("Max. karakter (0 = nincs)", PropertyKind.Integer, () => e.MaxChars, v => e.MaxChars = Math.Max(0, (int)v!)));
                rows.Add(Row("Tördelés", PropertyKind.Bool, () => e.Wrap, v => e.Wrap = (bool)v!));
                rows.Add(Row("Alapvonal a mező aljához", PropertyKind.Bool, () => e.BaselineAtBottom, v => e.BaselineAtBottom = (bool)v!, hint: "Nyomtatványmezőkhöz: az alapvonal a mező alja fölött"));
                rows.Add(Row("Alapvonal távolsága alulról", PropertyKind.Number, () => e.BottomBaselineInset, v => e.BottomBaselineInset = (double)v!));
            }
            if (e.Type is ElementType.CheckBox or ElementType.Mark)
            {
                rows.Add(Row("Jel", PropertyKind.Choice, () => e.MarkStyle, v => e.MarkStyle = (MarkStyle)v!, EnumChoices<MarkStyle>(m => m == MarkStyle.Cross ? "X" : "pipa")));
                rows.Add(Row("Keret rajzolása", PropertyKind.Bool, () => e.DrawFrame, v => e.DrawFrame = (bool)v!));
            }
            if (e.Type is ElementType.Line or ElementType.Rectangle or ElementType.CheckBox or ElementType.Mark)
            {
                rows.Add(Row("Vonalvastagság (mm)", PropertyKind.Number, () => e.StrokeWidth, v => e.StrokeWidth = Math.Clamp((double)v!, 0.05, 5)));
                rows.Add(Row("Szín", PropertyKind.Text, () => e.Color, v => e.Color = (string)v!));
            }
            if (e.Type is ElementType.Rectangle)
                rows.Add(Row("Kitöltés", PropertyKind.Text, () => e.FillColor, v => e.FillColor = (string)v!, hint: "#AARRGGBB vagy üres"));
            if (e.Type is ElementType.Image)
                rows.Add(Row("Képfájl", PropertyKind.Text, () => e.ImagePath, v => e.ImagePath = (string)v!));
            rows.Add(PropertyRow.Header("Viselkedés"));
            rows.Add(Row("Feltétel", PropertyKind.Text, () => e.Condition, v =>
            {
                if (!ConditionEvaluator.TryValidate((string)v!, out var err)) throw new ArgumentException(err);
                e.Condition = (string)v!;
            }, hint: "pl. service.returnReceipt && !recipient.domestic"));
            rows.Add(Row("Látható", PropertyKind.Bool, () => e.Visible, v => e.Visible = (bool)v!));
            rows.Add(Row("Nyomtatandó", PropertyKind.Bool, () => e.Printable, v => e.Printable = (bool)v!));
            rows.Add(Row("Zárolt (nem mozgatható)", PropertyKind.Bool, () => e.Locked, v => e.Locked = (bool)v!));
            rows.Add(Row("Rétegsorrend (Z)", PropertyKind.Integer, () => e.ZIndex, v => e.ZIndex = (int)v!));
        }
        Props.ItemsSource = rows;
    }

    private static double Positive(double v) => v > 0 ? v : throw new ArgumentException("Pozitív érték szükséges.");

    private void PropBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && sender is TextBox tb) tb.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
    }

    // ------------------------------------------------------------------ elemműveletek

    private void AddElement_Click(object sender, RoutedEventArgs e)
    {
        if (Page == null) return;
        var menu = new ContextMenu();
        foreach (var type in Enum.GetValues<ElementType>())
        {
            var mi = new MenuItem { Header = ElementItem.ElementTypeName(type) };
            mi.Click += (_, _) => AddElement(type);
            menu.Items.Add(mi);
        }
        menu.PlacementTarget = (UIElement)sender;
        menu.IsOpen = true;
    }

    private void AddElement(ElementType type)
    {
        if (Page == null || _t == null) return;
        Snapshot();
        var el = new TemplateElement
        {
            Type = type,
            Name = ElementItem.ElementTypeName(type),
            X = Units.RoundTenth(_t.WidthMm / 2 - 20), Y = Units.RoundTenth(_t.HeightMm / 2 - 3),
            Width = type is ElementType.CheckBox or ElementType.Mark ? 4 : type == ElementType.Line ? 40 : 40,
            Height = type is ElementType.CheckBox or ElementType.Mark ? 4 : type == ElementType.Line ? 0 : type == ElementType.MultilineText ? 20 : 6,
            Text = type == ElementType.StaticText ? "Szöveg" : "",
            Binding = type switch
            {
                ElementType.FieldText => "recipient.name",
                ElementType.MultilineText => "recipient.lines",
                ElementType.TrackingId => "tracking.formatted",
                ElementType.Barcode => "tracking.number",
                ElementType.CheckBox => "service.registered",
                _ => "",
            },
            DrawFrame = type == ElementType.CheckBox,
            ZIndex = Page.Elements.Count == 0 ? 0 : Page.Elements.Max(x => x.ZIndex) + 1,
            Condition = type == ElementType.Barcode ? "option.barcodeAllowed" : "",
        };
        if (type == ElementType.Image)
        {
            var dlg = new OpenFileDialog { Filter = "Képek (*.png;*.jpg;*.jpeg;*.tif;*.tiff;*.bmp)|*.png;*.jpg;*.jpeg;*.tif;*.tiff;*.bmp" };
            if (dlg.ShowDialog(Window.GetWindow(this)) != true) { _undo.RemoveAt(_undo.Count - 1); return; }
            el.ImagePath = CopyIntoTemplate(dlg.FileName, "images");
        }
        Page.Elements.Add(el);
        Changed();
        Preview.PageView.SetSelection(0, new[] { el.Id });
        SyncSelectionFromCanvas(new[] { el.Id });
    }

    private void DeleteElement_Click(object sender, RoutedEventArgs e)
    {
        var sel = SelectedElements;
        if (sel.Count == 0 || Page == null) return;
        Snapshot();
        foreach (var x in sel) Page.Elements.Remove(x);
        Preview.PageView.SetSelection(0, Array.Empty<string>());
        Changed();
        ShowProperties();
    }

    private void Copy_Click(object sender, RoutedEventArgs e) => _clipboard = SelectedElements.Select(x => x.Clone()).ToList();

    private void Paste_Click(object sender, RoutedEventArgs e)
    {
        if (_clipboard.Count == 0 || Page == null) return;
        Snapshot();
        var ids = new List<string>();
        foreach (var src in _clipboard)
        {
            var c = src.Clone();
            c.Id = Guid.NewGuid().ToString("N")[..8];
            c.X += 2; c.Y += 2;
            c.Locked = false;
            Page.Elements.Add(c);
            ids.Add(c.Id);
        }
        Changed();
        Preview.PageView.SetSelection(0, ids);
        SyncSelectionFromCanvas(ids);
    }

    private void DuplicateElement_Click(object sender, RoutedEventArgs e)
    {
        Copy_Click(sender, e);
        Paste_Click(sender, e);
    }

    private void ZUp_Click(object sender, RoutedEventArgs e) => ChangeZ(+1);
    private void ZDown_Click(object sender, RoutedEventArgs e) => ChangeZ(-1);

    private void ChangeZ(int d)
    {
        var sel = SelectedElements;
        if (sel.Count == 0) return;
        Snapshot();
        foreach (var x in sel) x.ZIndex += d;
        Changed();
        ShowProperties();
    }

    // ------------------------------------------------------------------ háttér

    private string CopyIntoTemplate(string source, string sub)
    {
        if (_t == null) return source;
        EnsureEditable();
        var dir = Path.Combine(Dir, sub);
        Directory.CreateDirectory(dir);
        var target = PostaPrint.Core.Text.FileNameTemplate.MakeUnique(dir, PostaPrint.Core.Text.TextNormalizer.FileSafe(Path.GetFileNameWithoutExtension(source), 60) + Path.GetExtension(source).ToLowerInvariant());
        File.Copy(source, target);
        return Path.GetRelativePath(Dir, target).Replace('\\', '/');
    }

    /// <summary>Beépített sablon első módosításakor saját másolat jön létre (a háttér- és képfájlok helye miatt).</summary>
    private void EnsureEditable()
    {
        if (_t == null || !_t.BuiltIn) return;
        var source = App.Services.Templates.Find(_t.Id)!;
        var copy = App.Services.Templates.Duplicate(source);
        var working = _t.DeepClone();
        working.Id = copy.Id;
        working.BuiltIn = false;
        working.BasedOn = copy.BasedOn;
        working.Name = copy.Name;
        _t = working;
        StatusText.Text = $"Saját másolat készült: {copy.Name}";
    }

    private void ImportBackground_Click(object sender, RoutedEventArgs e)
    {
        if (Page == null || _t == null) return;
        var dlg = new OpenFileDialog { Filter = "Beolvasott nyomtatvány (*.pdf;*.png;*.jpg;*.jpeg;*.tif;*.tiff)|*.pdf;*.png;*.jpg;*.jpeg;*.tif;*.tiff" };
        if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
        Snapshot();
        var rel = CopyIntoTemplate(dlg.FileName, "backgrounds");
        var bg = new BackgroundSpec { File = rel, Opacity = 0.6 };
        if (!bg.IsPdf)
        {
            try
            {
                var decoder = BitmapDecoder.Create(new Uri(dlg.FileName), BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                var f = decoder.Frames[0];
                var dpiX = f.DpiX > 1 ? f.DpiX : 300; var dpiY = f.DpiY > 1 ? f.DpiY : 300;
                bg.SourceWidthMm = Math.Round(f.PixelWidth / dpiX * 25.4, 2);
                bg.SourceHeightMm = Math.Round(f.PixelHeight / dpiY * 25.4, 2);
                StatusText.Text = $"Kép: {f.PixelWidth} × {f.PixelHeight} px, {dpiX:0} dpi → {bg.SourceWidthMm} × {bg.SourceHeightMm} mm. Ellenőrizze a valós méretet és a kivágást.";
            }
            catch (Exception ex) when (ex is NotSupportedException or IOException or FileFormatException)
            {
                MessageBox.Show(Window.GetWindow(this), "A kép nem olvasható: " + ex.Message);
                return;
            }
        }
        // A sablon oldalára átmásolt beépített sablonon is az aktuális oldal kapja a hátteret.
        Page!.Background = bg;
        Changed();
        ShowProperties();
    }

    private void RemoveBackground_Click(object sender, RoutedEventArgs e)
    {
        if (Page?.Background == null) return;
        Snapshot();
        Page.Background = null;
        Changed();
        ShowProperties();
    }

    private void RefScale_Click(object sender, RoutedEventArgs e)
    {
        if (Page?.Background is not { } bg) return;
        if (!double.TryParse(RefMeasured.Text.Replace('.', ','), NumberStyles.Float, Hu, out var m) || m <= 0 ||
            !double.TryParse(RefActual.Text.Replace('.', ','), NumberStyles.Float, Hu, out var a) || a <= 0)
        {
            StatusText.Text = "Adjon meg két pozitív távolságot.";
            return;
        }
        Snapshot();
        bg.Scale = Math.Round(bg.Scale * a / m, 5);
        Changed();
        ShowProperties();
        StatusText.Text = $"Új méretarány: {bg.Scale:0.#####}";
    }

    // ------------------------------------------------------------------ mentés, csomagok

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (_t == null) return;
        if (Keyboard.FocusedElement is TextBox tb) tb.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
        EnsureEditable();
        try
        {
            App.Services.Templates.Save(_t);
            _dirty = false;
            StatusText.Text = $"Mentve: {_t.Name} ({DateTime.Now:HH:mm})";
            LoadList(_t.Id);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            MessageBox.Show(Window.GetWindow(this), ex.Message);
        }
    }

    private void Duplicate_Click(object sender, RoutedEventArgs e)
    {
        if (TemplateList.SelectedItem is not TemplateListItem item) return;
        var copy = App.Services.Templates.Duplicate(item.Template);
        _dirty = false;
        LoadList(copy.Id);
        Open(copy);
    }

    private void NewTemplate_Click(object sender, RoutedEventArgs e)
    {
        var size = InputBox.Ask(Window.GetWindow(this)!, "Az új sablon mérete mm-ben (szélesség × magasság):", "Új sablon", "229 x 162");
        if (size == null) return;
        var parts = size.ToLowerInvariant().Replace('×', 'x').Split('x', StringSplitOptions.TrimEntries);
        if (parts.Length != 2 || !double.TryParse(parts[0].Replace('.', ','), NumberStyles.Float, Hu, out var w) || !double.TryParse(parts[1].Replace('.', ','), NumberStyles.Float, Hu, out var h) || w < 20 || h < 20)
        {
            MessageBox.Show(Window.GetWindow(this), "Érvénytelen méret.");
            return;
        }
        var t = new DocumentTemplate { Name = $"Saját sablon {w:0.#} × {h:0.#} mm", Kind = DocumentKind.Custom, WidthMm = w, HeightMm = h, Metadata = new TemplateMetadata { Author = Environment.UserName } };
        App.Services.Templates.Save(t);
        LoadList(t.Id);
        Open(App.Services.Templates.Find(t.Id)!);
    }

    private void UseInstead_Click(object sender, RoutedEventArgs e)
    {
        if (_t == null || _t.BuiltIn || string.IsNullOrEmpty(_t.BasedOn))
        {
            MessageBox.Show(Window.GetWindow(this), "Válasszon egy beépített sablonból készült saját másolatot.", "Sablon használata");
            return;
        }
        var store = App.Services.Templates;
        if (store.Overrides.TryGetValue(_t.BasedOn, out var current) && current == _t.Id)
        {
            store.Overrides.Remove(_t.BasedOn);
            StatusText.Text = "A beépített sablon van újra használatban.";
        }
        else
        {
            store.Overrides[_t.BasedOn] = _t.Id;
            StatusText.Text = $"Mostantól ez a sablon készül a(z) „{store.Find(_t.BasedOn)?.Name}” helyett (feladónként felülírható).";
        }
        App.Services.SaveTemplateOverrides();
        LoadList(_t.Id);
    }

    private void ImportPackage_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Filter = $"PostaPrint sablon-csomag (*{TemplatePackage.Extension})|*{TemplatePackage.Extension}" };
        if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
        try
        {
            var t = App.Services.Templates.Import(dlg.FileName);
            LoadList(t.Id);
            Open(t);
            StatusText.Text = $"Importálva: {t.Name} ({t.Version}). A kalibrációk változatlanok maradtak.";
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or System.Text.Json.JsonException or NotSupportedException)
        {
            MessageBox.Show(Window.GetWindow(this), "A csomag nem importálható: " + ex.Message);
        }
    }

    private void ExportPackage_Click(object sender, RoutedEventArgs e)
    {
        if (TemplateList.SelectedItem is not TemplateListItem item) return;
        var dlg = new SaveFileDialog { Filter = $"PostaPrint sablon-csomag (*{TemplatePackage.Extension})|*{TemplatePackage.Extension}", FileName = PostaPrint.Core.Text.TextNormalizer.FileSafe(item.Template.Name, 60) + TemplatePackage.Extension };
        if (dlg.ShowDialog(Window.GetWindow(this)) != true) return;
        App.Services.Templates.Export(item.Template, dlg.FileName);
        StatusText.Text = $"Exportálva: {dlg.FileName}";
    }

    private void DeleteTemplate_Click(object sender, RoutedEventArgs e)
    {
        if (TemplateList.SelectedItem is not TemplateListItem { Template.BuiltIn: false } item)
        {
            MessageBox.Show(Window.GetWindow(this), "Beépített sablon nem törölhető.");
            return;
        }
        if (MessageBox.Show(Window.GetWindow(this), $"Törli a(z) „{item.Template.Name}” sablont és a hozzá tartozó háttérfájlokat?", "Sablon törlése",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        App.Services.Templates.Delete(item.Template);
        App.Services.SaveTemplateOverrides();
        _t = null;
        _dirty = false;
        LoadList(null);
    }
}
