using System.Drawing.Imaging;

namespace ScreenTranslate.App.Capture;

public static class ScreenCaptureService
{
    /// <summary>Captures a screen region. Coordinates are physical pixels (the process is PerMonitorV2 DPI aware).</summary>
    public static Bitmap Capture(Rectangle region)
    {
        if (region.Width <= 0 || region.Height <= 0)
        {
            throw new ArgumentException("Capture region must not be empty.", nameof(region));
        }

        var bitmap = new Bitmap(region.Width, region.Height, PixelFormat.Format32bppRgb);
        try
        {
            using var graphics = Graphics.FromImage(bitmap);
            graphics.CopyFromScreen(region.Location, Point.Empty, region.Size, CopyPixelOperation.SourceCopy);
            return bitmap;
        }
        catch
        {
            bitmap.Dispose();
            throw;
        }
    }
}
