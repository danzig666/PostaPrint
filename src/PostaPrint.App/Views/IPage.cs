namespace PostaPrint.App.Views;

/// <summary>Az oldalak a főablak gyorsbillentyűit fogadhatják (Ctrl+N/S/P/Shift+P/F/Z/Y).</summary>
public interface IPage
{
    /// <summary>Oldal megjelenésekor (adatok frissítése).</summary>
    void OnShown() { }
    bool New() => false;
    bool Save() => false;
    bool Print() => false;
    bool ExportPdf() => false;
    bool Find() => false;
    bool Undo() => false;
    bool Redo() => false;
}
