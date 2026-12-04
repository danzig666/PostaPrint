using System.Collections;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using CommunityToolkit.Mvvm.ComponentModel;

namespace PostaPrint.App.Controls;

public enum PropertyKind { Header, Number, Integer, Text, Multiline, Bool, Choice, EditableChoice }

/// <summary>Egy szerkeszthető tulajdonság (szöveges/logikai érték, getter/setter párral).</summary>
public sealed class PropertyRow : ObservableObject
{
    private static readonly CultureInfo Hu = CultureInfo.GetCultureInfo("hu-HU");
    private readonly Func<object?> _get;
    private readonly Action<object?> _set;
    private string _error = "";

    public PropertyRow(string label, PropertyKind kind, Func<object?> get, Action<object?> set, IEnumerable? options = null, string hint = "")
    {
        Label = label; Kind = kind; _get = get; _set = set; Options = options; Hint = hint;
    }

    public static PropertyRow Header(string text) => new(text, PropertyKind.Header, () => null, _ => { });

    public string Label { get; }
    public PropertyKind Kind { get; }
    public IEnumerable? Options { get; }
    public string Hint { get; }
    public string Error { get => _error; private set => SetProperty(ref _error, value); }

    /// <summary>Hívódik minden sikeres módosítás után (újrarajzolás, visszavonási pont).</summary>
    public Action? OnChanged { get; set; }

    public string Text
    {
        get => _get() switch
        {
            double d => d.ToString("0.###", Hu),
            null => "",
            var o => o.ToString() ?? "",
        };
        set
        {
            try
            {
                object? v = Kind switch
                {
                    PropertyKind.Number => double.Parse(value.Replace('.', ','), NumberStyles.Float, Hu),
                    PropertyKind.Integer => int.Parse(value, CultureInfo.InvariantCulture),
                    _ => value,
                };
                _set(v);
                Error = "";
                OnChanged?.Invoke();
            }
            catch (Exception ex) when (ex is FormatException or OverflowException or ArgumentException)
            {
                Error = ex is ArgumentException ? ex.Message : "Érvénytelen szám";
            }
            OnPropertyChanged();
        }
    }

    public bool Flag
    {
        get => _get() is true;
        set { _set(value); OnChanged?.Invoke(); OnPropertyChanged(); }
    }

    public object? Selected
    {
        get => _get();
        set { if (value == null) return; _set(value); OnChanged?.Invoke(); OnPropertyChanged(); }
    }

    public void Refresh() => OnPropertyChanged(string.Empty);
}

public sealed class PropertyTemplateSelector : DataTemplateSelector
{
    public DataTemplate? HeaderTemplate { get; set; }
    public DataTemplate? TextTemplate { get; set; }
    public DataTemplate? MultilineTemplate { get; set; }
    public DataTemplate? BoolTemplate { get; set; }
    public DataTemplate? ChoiceTemplate { get; set; }
    public DataTemplate? EditableChoiceTemplate { get; set; }

    public override DataTemplate? SelectTemplate(object item, DependencyObject container) => (item as PropertyRow)?.Kind switch
    {
        PropertyKind.Header => HeaderTemplate,
        PropertyKind.Multiline => MultilineTemplate,
        PropertyKind.Bool => BoolTemplate,
        PropertyKind.Choice => ChoiceTemplate,
        PropertyKind.EditableChoice => EditableChoiceTemplate,
        _ => TextTemplate,
    };
}
