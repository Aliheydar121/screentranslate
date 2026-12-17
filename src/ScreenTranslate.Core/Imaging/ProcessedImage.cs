using System.Drawing;

namespace ScreenTranslate.Core.Imaging;

/// <summary>An OCR-ready bitmap produced by <see cref="Abstractions.IImagePreprocessor"/>. Owns and disposes its bitmap.</summary>
public sealed class ProcessedImage : IDisposable
{
    private bool _disposed;

    public ProcessedImage(Bitmap bitmap, int scaleFactor)
    {
        Bitmap = bitmap ?? throw new ArgumentNullException(nameof(bitmap));
        ScaleFactor = scaleFactor;
    }

    public Bitmap Bitmap { get; }

    /// <summary>The integer factor the source region was upscaled by (1, 2 or 3).</summary>
    public int ScaleFactor { get; }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Bitmap.Dispose();
    }
}
