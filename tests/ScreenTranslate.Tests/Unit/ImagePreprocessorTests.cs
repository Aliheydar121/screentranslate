using System.Drawing;
using System.Drawing.Imaging;
using ScreenTranslate.Core.Imaging;

namespace ScreenTranslate.Tests.Unit;

public class ImagePreprocessorTests
{
    private static Bitmap Solid(int width, int height, Color color)
    {
        var bitmap = new Bitmap(width, height, PixelFormat.Format24bppRgb);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(color);
        return bitmap;
    }

    [Fact]
    public void Process_SmallRegion_UsesThreeTimesUpscalePlusBorder()
    {
        using var source = Solid(20, 10, Color.Red);
        using var processed = new ImagePreprocessor().Process(source);

        Assert.Equal(3, processed.ScaleFactor);
        Assert.Equal(20 * 3 + 24, processed.Bitmap.Width);
        Assert.Equal(10 * 3 + 24, processed.Bitmap.Height);
    }

    [Fact]
    public void Process_TallRegion_UsesTwoTimesUpscale()
    {
        using var source = Solid(200, 300, Color.White);
        using var processed = new ImagePreprocessor().Process(source);

        Assert.Equal(2, processed.ScaleFactor);
        Assert.Equal(200 * 2 + 24, processed.Bitmap.Width);
        Assert.Equal(300 * 2 + 24, processed.Bitmap.Height);
    }

    [Fact]
    public void Process_RegionAtSmallTextThreshold_UsesThreeTimesUpscale()
    {
        using var source = Solid(100, 120, Color.White);
        using var processed = new ImagePreprocessor().Process(source);

        Assert.Equal(3, processed.ScaleFactor);
    }

    [Fact]
    public void Process_RegionJustAboveThreshold_UsesTwoTimesUpscale()
    {
        using var source = Solid(100, 121, Color.White);
        using var processed = new ImagePreprocessor().Process(source);

        Assert.Equal(2, processed.ScaleFactor);
    }

    [Fact]
    public void Process_ConvertsToGrayscale_UsingLuminanceWeights()
    {
        var options = new PreprocessOptions { BorderPx = 0 };
        using var source = Solid(10, 10, Color.FromArgb(255, 0, 0));
        using var processed = new ImagePreprocessor(options).Process(source);

        var pixel = processed.Bitmap.GetPixel(15, 15);
        Assert.Equal(pixel.R, pixel.G);
        Assert.Equal(pixel.G, pixel.B);
        Assert.InRange(pixel.R, 73, 79); // 0.299 * 255 = 76
    }

    [Theory]
    [InlineData(0, 255, 0, 150)]   // 0.587 * 255
    [InlineData(0, 0, 255, 29)]    // 0.114 * 255
    public void Process_Grayscale_MatchesLuminanceForPrimaryColors(int r, int g, int b, int expectedGray)
    {
        var options = new PreprocessOptions { BorderPx = 0 };
        using var source = Solid(10, 10, Color.FromArgb(r, g, b));
        using var processed = new ImagePreprocessor(options).Process(source);

        var pixel = processed.Bitmap.GetPixel(15, 15);
        Assert.InRange(pixel.R, expectedGray - 3, expectedGray + 3);
    }

    [Fact]
    public void Process_AddsWhiteBorder()
    {
        using var source = Solid(20, 20, Color.Black);
        using var processed = new ImagePreprocessor().Process(source);

        var corner = processed.Bitmap.GetPixel(2, 2);
        Assert.Equal(255, corner.R);
        Assert.Equal(255, corner.G);
        Assert.Equal(255, corner.B);
    }

    [Fact]
    public void Process_ReducesScale_WhenLongSideWouldExceedCap()
    {
        // 300x10 at 3x would be 924px wide (> 500 cap); 1x gives 324px.
        var options = new PreprocessOptions { MaxLongSidePx = 500 };
        using var source = Solid(300, 10, Color.White);
        using var processed = new ImagePreprocessor(options).Process(source);

        Assert.Equal(1, processed.ScaleFactor);
        Assert.Equal(300 + 24, processed.Bitmap.Width);
    }

    [Fact]
    public void Process_StepsDownOneScaleLevel_WhenCapAllowsTwoTimes()
    {
        // 300x10 at 3x = 924px (> 700), at 2x = 624px (fits).
        var options = new PreprocessOptions { MaxLongSidePx = 700 };
        using var source = Solid(300, 10, Color.White);
        using var processed = new ImagePreprocessor(options).Process(source);

        Assert.Equal(2, processed.ScaleFactor);
        Assert.Equal(300 * 2 + 24, processed.Bitmap.Width);
    }

    [Fact]
    public void Process_SinglePixelImage_DoesNotThrow()
    {
        using var source = Solid(1, 1, Color.White);
        using var processed = new ImagePreprocessor().Process(source);

        Assert.Equal(27, processed.Bitmap.Width);
        Assert.Equal(27, processed.Bitmap.Height);
    }

    [Fact]
    public void Process_DoesNotDisposeSource()
    {
        using var source = Solid(16, 16, Color.White);
        using var processed = new ImagePreprocessor().Process(source);

        Assert.Equal(16, source.Width);
    }

    [Fact]
    public void Process_NullSource_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => new ImagePreprocessor().Process(null!));
    }
}
