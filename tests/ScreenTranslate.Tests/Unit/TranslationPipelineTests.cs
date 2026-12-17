using System.Drawing;
using ScreenTranslate.Core.Abstractions;
using ScreenTranslate.Core.Ocr;
using ScreenTranslate.Core.Pipeline;
using ScreenTranslate.Core.Translation;
using ScreenTranslate.Tests.Support;

namespace ScreenTranslate.Tests.Unit;

public class TranslationPipelineTests
{
    private static PipelineOptions Options => new() { SourceOcrLanguage = "en", TargetLanguage = "DE" };

    private static (TranslationPipeline Pipeline, FakePreprocessor Pre, FakeOcrEngine Ocr, FakeTranslator Translator) Create()
    {
        var pre = new FakePreprocessor();
        var ocr = new FakeOcrEngine();
        var translator = new FakeTranslator();
        return (new TranslationPipeline(pre, ocr, translator), pre, ocr, translator);
    }

    [Fact]
    public async Task TranslateImage_Success_RunsAllStagesAndReturnsNormalizedText()
    {
        var (pipeline, pre, ocr, translator) = Create();
        ocr.Result = new OcrResult("  Hello   world \r\n\r\n\r\n\r\nSecond line  ", 0.9f, 2);
        translator.Response = new TranslationResponse("Hallo   Welt\nZweite Zeile", "EN");
        var progress = new RecordingProgress<PipelineStage>();
        using var source = new Bitmap(8, 8);

        var result = await pipeline.TranslateImageAsync(source, Options, progress);

        Assert.True(result.IsSuccess);
        Assert.Null(result.Error);
        Assert.Equal("Hello   world\n\nSecond line", result.SourceText);
        Assert.Equal("Hallo   Welt\nZweite Zeile", result.TranslatedText);
        Assert.Equal("EN", result.DetectedSourceLanguage);
        Assert.Equal(1, pre.Calls);
        Assert.Equal(1, ocr.Calls);
        Assert.Equal("en", ocr.LastLanguage);
        Assert.Equal(new TranslationRequest("Hello   world\n\nSecond line", "EN", "DE"), translator.LastRequest);
        Assert.Equal([PipelineStage.Preprocess, PipelineStage.Ocr, PipelineStage.Translate], progress.Values);
        Assert.True(result.Timings.TotalMs >= 0);
        Assert.True(result.Timings.OcrMs >= 0);
        Assert.True(result.Timings.TranslateMs >= 0);
    }

    [Fact]
    public async Task TranslateImage_DisposesProcessedImage()
    {
        var (pipeline, _, ocr, _) = Create();
        using var source = new Bitmap(8, 8);

        await pipeline.TranslateImageAsync(source, Options);

        var image = ocr.LastImage;
        Assert.NotNull(image);
        Assert.ThrowsAny<Exception>(() =>
        {
            _ = image!.Bitmap.Width;
        });
    }

    [Theory]
    [InlineData("   \n\t ")]
    [InlineData("... --- !!!")]
    public async Task TranslateImage_NoMeaningfulText_ReturnsNoTextDetected_AndSkipsTranslator(string rawOcrText)
    {
        var (pipeline, _, ocr, translator) = Create();
        ocr.Result = new OcrResult(rawOcrText, 0.4f, 2);
        using var source = new Bitmap(8, 8);

        var result = await pipeline.TranslateImageAsync(source, Options);

        Assert.False(result.IsSuccess);
        Assert.Equal(PipelineErrorCode.NoTextDetected, result.Error?.Code);
        Assert.Null(result.SourceText);
        Assert.Equal(0, translator.Calls);
    }

    [Fact]
    public async Task TranslateImage_OcrLanguageUnavailable_MapsError()
    {
        var (pipeline, _, ocr, translator) = Create();
        ocr.ExceptionToThrow = new OcrException(OcrErrorCode.LanguageUnavailable, "missing model");
        using var source = new Bitmap(8, 8);

        var result = await pipeline.TranslateImageAsync(source, Options);

        Assert.False(result.IsSuccess);
        Assert.Equal(PipelineErrorCode.OcrLanguageUnavailable, result.Error?.Code);
        Assert.Equal(0, translator.Calls);
    }

    [Fact]
    public async Task TranslateImage_OcrFailure_MapsToOcrFailed()
    {
        var (pipeline, _, ocr, translator) = Create();
        ocr.ExceptionToThrow = new OcrException(OcrErrorCode.Failed, "native failure");
        using var source = new Bitmap(8, 8);

        var result = await pipeline.TranslateImageAsync(source, Options);

        Assert.False(result.IsSuccess);
        Assert.Equal(PipelineErrorCode.OcrFailed, result.Error?.Code);
        Assert.Equal(0, translator.Calls);
    }

    [Fact]
    public async Task TranslateImage_UnexpectedOcrException_MapsToOcrFailed()
    {
        var (pipeline, _, ocr, _) = Create();
        ocr.ExceptionToThrow = new InvalidOperationException("boom");
        using var source = new Bitmap(8, 8);

        var result = await pipeline.TranslateImageAsync(source, Options);

        Assert.False(result.IsSuccess);
        Assert.Equal(PipelineErrorCode.OcrFailed, result.Error?.Code);
    }

    [Fact]
    public async Task TranslateImage_PreprocessorFailure_MapsToUnexpected_AndSkipsOcr()
    {
        var (pipeline, pre, ocr, translator) = Create();
        pre.ExceptionToThrow = new InvalidOperationException("bad image");
        using var source = new Bitmap(8, 8);

        var result = await pipeline.TranslateImageAsync(source, Options);

        Assert.False(result.IsSuccess);
        Assert.Equal(PipelineErrorCode.Unexpected, result.Error?.Code);
        Assert.Equal(0, ocr.Calls);
        Assert.Equal(0, translator.Calls);
    }

    [Theory]
    [InlineData(TranslationErrorCode.MissingApiKey, PipelineErrorCode.MissingApiKey)]
    [InlineData(TranslationErrorCode.InvalidApiKey, PipelineErrorCode.InvalidApiKey)]
    [InlineData(TranslationErrorCode.QuotaExceeded, PipelineErrorCode.QuotaExceeded)]
    [InlineData(TranslationErrorCode.RateLimited, PipelineErrorCode.RateLimited)]
    [InlineData(TranslationErrorCode.NetworkUnavailable, PipelineErrorCode.NetworkUnavailable)]
    [InlineData(TranslationErrorCode.Timeout, PipelineErrorCode.Timeout)]
    [InlineData(TranslationErrorCode.ServiceUnavailable, PipelineErrorCode.ServiceUnavailable)]
    [InlineData(TranslationErrorCode.InvalidInput, PipelineErrorCode.InvalidInput)]
    [InlineData(TranslationErrorCode.Unknown, PipelineErrorCode.Unexpected)]
    public async Task TranslateImage_TranslatorErrors_AreMapped_AndSourceTextIsPreserved(
        TranslationErrorCode providerCode, PipelineErrorCode expectedCode)
    {
        var (pipeline, _, _, translator) = Create();
        translator.ExceptionToThrow = new TranslationProviderException(providerCode, "user facing message");
        using var source = new Bitmap(8, 8);

        var result = await pipeline.TranslateImageAsync(source, Options);

        Assert.False(result.IsSuccess);
        Assert.Equal(expectedCode, result.Error?.Code);
        Assert.Equal("user facing message", result.Error?.Message);
        Assert.Equal("Hello", result.SourceText);
        Assert.Null(result.TranslatedText);
    }

    [Fact]
    public async Task TranslateImage_UnexpectedTranslatorException_MapsToUnexpected_WithGenericMessage()
    {
        var (pipeline, _, _, translator) = Create();
        translator.ExceptionToThrow = new InvalidOperationException("secret internal detail");
        using var source = new Bitmap(8, 8);

        var result = await pipeline.TranslateImageAsync(source, Options);

        Assert.False(result.IsSuccess);
        Assert.Equal(PipelineErrorCode.Unexpected, result.Error?.Code);
        Assert.DoesNotContain("secret internal detail", result.Error?.Message, StringComparison.Ordinal);
        Assert.Equal("Hello", result.SourceText);
    }

    [Fact]
    public async Task TranslateImage_UnknownSourceLanguage_SendsNullSourceCode()
    {
        var (pipeline, _, _, translator) = Create();
        using var source = new Bitmap(8, 8);

        var result = await pipeline.TranslateImageAsync(source, new PipelineOptions { SourceOcrLanguage = "xx", TargetLanguage = "DE" });

        Assert.True(result.IsSuccess);
        Assert.Null(translator.LastRequest?.SourceLanguageCode);
    }

    [Fact]
    public async Task TranslateImage_CancelledBeforeStart_ReturnsCancelled_WithoutWork()
    {
        var (pipeline, pre, ocr, translator) = Create();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        using var source = new Bitmap(8, 8);

        var result = await pipeline.TranslateImageAsync(source, Options, null, cts.Token);

        Assert.False(result.IsSuccess);
        Assert.Equal(PipelineErrorCode.Cancelled, result.Error?.Code);
        Assert.Equal(0, pre.Calls);
        Assert.Equal(0, ocr.Calls);
        Assert.Equal(0, translator.Calls);
    }

    [Fact]
    public async Task TranslateImage_CancelledDuringOcr_ReturnsCancelled_AndSkipsTranslation()
    {
        var (pipeline, _, ocr, translator) = Create();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        ocr.OnRecognize = async ct =>
        {
            started.SetResult();
            await Task.Delay(Timeout.Infinite, ct);
        };
        using var cts = new CancellationTokenSource();
        using var source = new Bitmap(8, 8);

        var run = pipeline.TranslateImageAsync(source, Options, null, cts.Token);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cts.Cancel();
        var result = await run;

        Assert.False(result.IsSuccess);
        Assert.Equal(PipelineErrorCode.Cancelled, result.Error?.Code);
        Assert.Equal(0, translator.Calls);
    }

    [Fact]
    public async Task TranslateImage_CancelledDuringTranslate_ReturnsCancelled_WithSourceText()
    {
        var (pipeline, _, _, translator) = Create();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        translator.OnTranslate = async ct =>
        {
            started.SetResult();
            await Task.Delay(Timeout.Infinite, ct);
        };
        using var cts = new CancellationTokenSource();
        using var source = new Bitmap(8, 8);

        var run = pipeline.TranslateImageAsync(source, Options, null, cts.Token);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cts.Cancel();
        var result = await run;

        Assert.False(result.IsSuccess);
        Assert.Equal(PipelineErrorCode.Cancelled, result.Error?.Code);
        Assert.Equal("Hello", result.SourceText);
    }

    [Fact]
    public async Task TranslateText_Success_SkipsPreprocessAndOcr()
    {
        var (pipeline, pre, ocr, translator) = Create();
        translator.Response = new TranslationResponse("Bearbeiteter Text", "EN");
        var progress = new RecordingProgress<PipelineStage>();

        var result = await pipeline.TranslateTextAsync("  Edited text  ", Options, progress);

        Assert.True(result.IsSuccess);
        Assert.Equal("Edited text", result.SourceText);
        Assert.Equal("Bearbeiteter Text", result.TranslatedText);
        Assert.Equal(0, pre.Calls);
        Assert.Equal(0, ocr.Calls);
        Assert.Equal(new TranslationRequest("Edited text", "EN", "DE"), translator.LastRequest);
        Assert.Equal([PipelineStage.Translate], progress.Values);
        Assert.Equal(0, result.Timings.OcrMs);
        Assert.Equal(0, result.Timings.PreprocessMs);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task TranslateText_EmptyText_ReturnsInvalidInput_WithoutCallingTranslator(string text)
    {
        var (pipeline, _, _, translator) = Create();

        var result = await pipeline.TranslateTextAsync(text, Options);

        Assert.False(result.IsSuccess);
        Assert.Equal(PipelineErrorCode.InvalidInput, result.Error?.Code);
        Assert.Equal(0, translator.Calls);
    }

    [Fact]
    public async Task TranslateText_ProviderFailure_MapsError_AndPreservesSourceText()
    {
        var (pipeline, _, _, translator) = Create();
        translator.ExceptionToThrow = new TranslationProviderException(TranslationErrorCode.InvalidApiKey, "DeepL rejected the API key. Check it in Settings.");

        var result = await pipeline.TranslateTextAsync("Edited text", Options);

        Assert.False(result.IsSuccess);
        Assert.Equal(PipelineErrorCode.InvalidApiKey, result.Error?.Code);
        Assert.Equal("Edited text", result.SourceText);
        Assert.Null(result.TranslatedText);
    }

    [Fact]
    public async Task TranslateText_Cancelled_ReturnsCancelled_WithoutCallingTranslator()
    {
        var (pipeline, _, _, translator) = Create();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var result = await pipeline.TranslateTextAsync("Edited text", Options, null, cts.Token);

        Assert.False(result.IsSuccess);
        Assert.Equal(PipelineErrorCode.Cancelled, result.Error?.Code);
        Assert.Equal("Edited text", result.SourceText);
        Assert.Equal(0, translator.Calls);
    }

    [Fact]
    public void Constructor_NullDependencies_Throw()
    {
        var pre = new FakePreprocessor();
        var ocr = new FakeOcrEngine();
        var translator = new FakeTranslator();
        Assert.Throws<ArgumentNullException>(() => new TranslationPipeline(null!, ocr, translator));
        Assert.Throws<ArgumentNullException>(() => new TranslationPipeline(pre, null!, translator));
        Assert.Throws<ArgumentNullException>(() => new TranslationPipeline(pre, ocr, null!));
    }
}
