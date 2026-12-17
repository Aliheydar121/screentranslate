using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using ScreenTranslate.Core.Abstractions;

namespace ScreenTranslate.Core.Imaging;

/// <summary>
/// Prepares a captured region for Tesseract: grayscale conversion, upscaling for small screen fonts
/// and a white border. Deliberately no thresholding — Tesseract performs its own Otsu binarization
/// and hard thresholding harms anti-aliased text.
/// </summary>
public sealed class ImagePreprocessor : IImagePreprocessor
{
    // Row-vector color matrix producing luminance (0.299 R + 0.587 G + 0.114 B) in every channel.
    private static readonly ColorMatrix GrayscaleMatrix = new(
    [
        [0.299f, 0.299f, 0.299f, 0f, 0f],
        [0.587f, 0.587f, 0.587f, 0f, 0f],
        [0.114f, 0.114f, 0.114f, 0f, 0f],
        [0f, 0f, 0f, 1f, 0f],
        [0f, 0f, 0f, 0f, 1f],
    ]);

    private readonly PreprocessOptions _options;

    public ImagePreprocessor(PreprocessOptions? options = null)
    {
        _options = options ?? new PreprocessOptions();
    }

    public ProcessedImage Process(Bitmap source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (source.Width <= 0 || source.Height <= 0)
        {
            throw new ArgumentException("Source image has no pixels.", nameof(source));
        }

        var scale = ComputeScale(source.Width, source.Height);
        var border = _options.BorderPx;
        var width = source.Width * scale + border * 2;
        var height = source.Height * scale + border * 2;

        var output = new Bitmap(width, height, PixelFormat.Format24bppRgb);
        try
        {
            using (var graphics = Graphics.FromImage(output))
            {
                graphics.Clear(Color.White);
                graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;
                graphics.CompositingQuality = CompositingQuality.HighQuality;
                graphics.SmoothingMode = SmoothingMode.None;

                using var attributes = new ImageAttributes();
                attributes.SetColorMatrix(GrayscaleMatrix);
                var destination = new Rectangle(border, border, source.Width * scale, source.Height * scale);
                graphics.DrawImage(source, destination, 0, 0, source.Width, source.Height, GraphicsUnit.Pixel, attributes);
            }

            return new ProcessedImage(output, scale);
        }
        catch
        {
            output.Dispose();
            throw;
        }
    }

    private int ComputeScale(int width, int height)
    {
        var scale = height <= _options.SmallTextHeightThresholdPx
            ? _options.SmallTextUpscale
            : _options.NormalUpscale;

        var longSide = Math.Max(width, height);
        while (scale > 1 && (longSide * (long)scale + 2L * _options.BorderPx) > _options.MaxLongSidePx)
        {
            scale--;
        }

        return Math.Max(1, scale);
    }
}
