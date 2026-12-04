using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace PostaPrint.App.Services;

/// <summary>
/// Minden ablakot a monitor munkaterületére igazít (nagy Windows-méretezés, kis felbontás): a túl nagy
/// ablak kisebb lesz vagy teljes méretre nyílik, a címsor mindig a képernyőn marad, így az ablak
/// mozgatható és bezárható. Képpontokban számol, ezért vegyes DPI-jű monitorokon is helyes.
/// </summary>
public static class WindowFit
{
    /// <summary>Egyszer, az alkalmazás indulásakor: minden (később nyíló) ablakra érvényes.</summary>
    public static void Register()
    {
        EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent,
            new RoutedEventHandler((s, _) => { if (s is Window w) Fit(w); }));
    }

    public readonly record struct Box(double X, double Y, double W, double H)
    {
        public double Right => X + W;
        public double Bottom => Y + H;
    }

    /// <summary>
    /// A tiszta számítás (tesztelhető): az ablak téglalapja a munkaterületen belül. Ha nagyobb, levágjuk;
    /// ha kilóg, beljebb toljuk (a bal felső sarok – és vele a címsor – mindig látszik).
    /// </summary>
    public static Box Clamp(Box window, Box work)
    {
        var w = Math.Min(window.W, work.W);
        var h = Math.Min(window.H, work.H);
        var x = Math.Max(work.X, Math.Min(window.X, work.Right - w));
        var y = Math.Max(work.Y, Math.Min(window.Y, work.Bottom - h));
        return new Box(x, y, w, h);
    }

    /// <summary>Kell-e teljes méretre nyitni (a kért méret nem fér el a munkaterületen).</summary>
    public static bool TooBig(Box window, Box work) => window.W > work.W + 1 || window.H > work.H + 1;

    public static void Fit(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero || window.WindowState != WindowState.Normal) return;
        var work = WorkArea(hwnd);
        if (work is not { } wa) return;
        var dpi = VisualTreeHelper.GetDpi(window);

        // A minimális méret se lehessen nagyobb a munkaterületnél (különben a Windows nem engedi kisebbre).
        var workDipW = wa.W / dpi.DpiScaleX;
        var workDipH = wa.H / dpi.DpiScaleY;
        if (window.MinWidth > workDipW) window.MinWidth = Math.Floor(workDipW);
        if (window.MinHeight > workDipH) window.MinHeight = Math.Floor(workDipH);

        if (!GetWindowRect(hwnd, out var r)) return;
        // Windows 10/11-en az ablak téglalapja láthatatlan árnyékkeretet is tartalmaz; a látható keretet igazítjuk.
        var vis = r;
        if (DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out var ext, Marshal.SizeOf<RECT>()) == 0) vis = ext;
        var current = new Box(vis.Left, vis.Top, vis.Right - vis.Left, vis.Bottom - vis.Top);

        // A főablak (átméretezhető) kis képernyőn teljes méretre nyílik; a többi ablak csak befér.
        if (TooBig(current, wa) && window == Application.Current?.MainWindow && window.ResizeMode is ResizeMode.CanResize or ResizeMode.CanResizeWithGrip)
        {
            window.WindowState = WindowState.Maximized;
            return;
        }
        var fit = Clamp(current, wa);
        if (fit == current) return;
        // Vissza a teljes (árnyékos) téglalapra.
        int dl = vis.Left - r.Left, dt = vis.Top - r.Top, dr = r.Right - vis.Right, db = r.Bottom - vis.Bottom;
        SetWindowPos(hwnd, IntPtr.Zero, (int)fit.X - dl, (int)fit.Y - dt, (int)fit.W + dl + dr, (int)fit.H + dt + db, SWP_NOZORDER | SWP_NOACTIVATE);
    }

    private static Box? WorkArea(IntPtr hwnd)
    {
        var mon = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        if (mon == IntPtr.Zero) return null;
        var info = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
        if (!GetMonitorInfo(mon, ref info)) return null;
        var w = info.rcWork;
        return new Box(w.Left, w.Top, w.Right - w.Left, w.Bottom - w.Top);
    }

    private const uint MONITOR_DEFAULTTONEAREST = 2;
    private const uint SWP_NOZORDER = 0x0004, SWP_NOACTIVATE = 0x0010;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MONITORINFO { public int cbSize; public RECT rcMonitor; public RECT rcWork; public uint dwFlags; }

    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO info);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out RECT value, int size);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
}
