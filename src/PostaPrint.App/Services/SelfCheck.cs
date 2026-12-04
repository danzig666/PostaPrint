using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace PostaPrint.App.Services;

/// <summary>
/// Önellenőrzés: a főablak képének mentése PNG-be és kilépés (--screenshot &lt;fájl&gt;). Fejlesztéshez és
/// a felület gépi ellenőrzéséhez; a felhasználói adatokat nem módosítja.
/// </summary>
public static class SelfCheck
{
    public static void CaptureAndExit(Window window, string path)
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            try
            {
                window.UpdateLayout();
                var dpi = VisualTreeHelper.GetDpi(window);
                var content = (FrameworkElement)window.Content;
                var bmp = new RenderTargetBitmap((int)(content.ActualWidth * dpi.DpiScaleX), (int)(content.ActualHeight * dpi.DpiScaleY),
                    dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
                var dv = new DrawingVisual();
                using (var dc = dv.RenderOpen())
                {
                    dc.DrawRectangle((Brush?)window.TryFindResource("SolidBackgroundFillColorBaseBrush") ?? Brushes.White, null, new Rect(0, 0, content.ActualWidth, content.ActualHeight));
                    dc.DrawRectangle(new VisualBrush(content), null, new Rect(0, 0, content.ActualWidth, content.ActualHeight));
                }
                bmp.Render(dv);
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(bmp));
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
                using var fs = File.Create(path);
                enc.Save(fs);
            }
            finally
            {
                Application.Current.Shutdown();
            }
        };
        timer.Start();
    }
}
