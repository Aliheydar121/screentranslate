using System.Drawing;
using ScreenTranslate.Core.Imaging;
using ScreenTranslate.Core.Ocr;
using ScreenTranslate.Tests.Support;

namespace ScreenTranslate.Tests.Integration;

[Collection("tesseract")]
[Trait("Category", "Integration")]
public class TesseractEngineTests
{
    private readonly TessdataFixture _tessdata;

    public TesseractEngineTests(TessdataFixture tessdata)
    {
        _tessdata = tessdata;
    }

    [Theory]
    [InlineData("en", true)]
    [InlineData("ru", true)]
    [InlineData("el", true)]
    [InlineData("EN", true)]
    [InlineData("fr", false)]
    [InlineData("xx", false)]
    public void IsLanguageAvailable_ReflectsProvisionedModels(string code, bool expected)
    {
        using var engine = _tessdata.CreateEngine();
        Assert.Equal(expected, engine.IsLanguageAvailable(code));
    }

    [Fact]
    public void IsLanguageAvailable_EmptyDirectory_ReturnsFalse()
    {
        using var temp = new TempDirectory();
        using var engine = new TesseractOcrEngine(temp.Path);

        Assert.False(engine.IsLanguageAvailable("en"));
    }

    [Fact]
    public async Task Recognize_WithMissingModel_ThrowsLanguageUnavailable()
    {
        using var temp = new TempDirectory();
        using var engine = new TesseractOcrEngine(temp.Path);
        using var source = new Bitmap(40, 20);
        using var processed = new ImagePreprocessor().Process(source);

        var ex = await Assert.ThrowsAsync<OcrException>(() => engine.RecognizeAsync(processed, "en", CancellationToken.None));

        Assert.Equal(OcrErrorCode.LanguageUnavailable, ex.Code);
    }

    [Fact]
    public async Task Recognize_WithUnknownLanguageCode_ThrowsLanguageUnavailable()
    {
        using var engine = _tessdata.CreateEngine();
        using var source = new Bitmap(40, 20);
        using var processed = new ImagePreprocessor().Process(source);

        var ex = await Assert.ThrowsAsync<OcrException>(() => engine.RecognizeAsync(processed, "xx", CancellationToken.None));

        Assert.Equal(OcrErrorCode.LanguageUnavailable, ex.Code);
    }

    [Fact]
    public async Task Recognize_AfterDispose_ThrowsObjectDisposed()
    {
        var engine = _tessdata.CreateEngine();
        using var source = new Bitmap(40, 20);
        using var processed = new ImagePreprocessor().Process(source);
        engine.Dispose();

        await Assert.ThrowsAsync<ObjectDisposedException>(() => engine.RecognizeAsync(processed, "en", CancellationToken.None));
    }

    [Fact]
    public async Task Recognize_BlankImage_ReturnsNoMeaningfulText()
    {
        using var engine = _tessdata.CreateEngine();
        using var source = new Bitmap(120, 40);
        using (var graphics = Graphics.FromImage(source))
        {
            graphics.Clear(Color.White);
        }

        using var processed = new ImagePreprocessor().Process(source);
        var result = await engine.RecognizeAsync(processed, "en", CancellationToken.None);

        Assert.False(OcrTextNormalizer.HasMeaningfulText(OcrTextNormalizer.Normalize(result.Text)));
    }

    [Fact]
    public async Task Recognize_PreCancelledToken_ThrowsOperationCanceled()
    {
        using var engine = _tessdata.CreateEngine();
        using var source = new Bitmap(40, 20);
        using var processed = new ImagePreprocessor().Process(source);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => engine.RecognizeAsync(processed, "en", cts.Token));
    }

    [Fact]
    public void WarmUp_InitializesEngine_AndSwitchingLanguagesWorks()
    {
        using var engine = _tessdata.CreateEngine();

        engine.WarmUp("en");
        engine.WarmUp("ru");
        engine.WarmUp("el");
        engine.WarmUp("en");
    }
}
