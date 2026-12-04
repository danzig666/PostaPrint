using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace PostaPrint.App.Services;

public static class UiHelpers
{
    public static T? FindChild<T>(DependencyObject root, Func<T, bool>? match = null) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var c = VisualTreeHelper.GetChild(root, i);
            if (c is T t && (match == null || match(t))) return t;
            if (FindChild(c, match) is { } found) return found;
        }
        return null;
    }

    /// <summary>A DatePicker beépített (angol) „Select a date” helyőrzőjének cseréje.</summary>
    public static void LocalizeDatePicker(DatePicker dp)
    {
        var tb = FindChild<DatePickerTextBox>(dp);
        if (tb == null) return;
        tb.ApplyTemplate();
        if (tb.Template?.FindName("PART_Watermark", tb) is ContentControl wm) wm.Content = "Dátum…";
        else if (FindChild<ContentControl>(tb, c => c.Name == "PART_Watermark") is { } wm2) wm2.Content = "Dátum…";
    }
}
