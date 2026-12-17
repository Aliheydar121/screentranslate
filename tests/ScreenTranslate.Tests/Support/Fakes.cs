using System.Drawing;
using ScreenTranslate.Core.Abstractions;
using ScreenTranslate.Core.Imaging;

namespace ScreenTranslate.Tests.Support;

internal sealed class FakePreprocessor : IImagePreprocessor
{
    public int Calls { get; private set; }

    public Exception? ExceptionToThrow { get; set; }

    public ProcessedImage Process(Bitmap source)
    {
        Calls++;
        if (ExceptionToThrow is not null)
        {
            throw ExceptionToThrow;
        }

        return new ProcessedImage(new Bitmap(4, 4), 2);
    }
}

internal sealed class FakeOcrEngine : IOcrEngine
{
    public int Calls { get; private set; }

    public OcrResult Result { get; set; } = new("Hello", 0.9f, 1);

    public Exception? ExceptionToThrow { get; set; }

    public Func<CancellationToken, Task>? OnRecognize { get; set; }

    public ProcessedImage? LastImage { get; private set; }

    public string? LastLanguage { get; private set; }

    public bool Available { get; set; } = true;

    public bool IsLanguageAvailable(string languageCode) => Available;

    public async Task<OcrResult> RecognizeAsync(ProcessedImage image, string languageCode, CancellationToken ct)
    {
        Calls++;
        LastImage = image;
        LastLanguage = languageCode;
        if (OnRecognize is not null)
        {
            await OnRecognize(ct);
        }

        ct.ThrowIfCancellationRequested();
        if (ExceptionToThrow is not null)
        {
            throw ExceptionToThrow;
        }

        return Result;
    }

    public void Dispose()
    {
    }
}

internal sealed class FakeTranslator : ITranslationProvider
{
    public string Id => "fake";

    public int Calls { get; private set; }

    public TranslationRequest? LastRequest { get; private set; }

    public TranslationResponse Response { get; set; } = new("Hallo", "EN");

    public Exception? ExceptionToThrow { get; set; }

    public Func<CancellationToken, Task>? OnTranslate { get; set; }

    public async Task<TranslationResponse> TranslateAsync(TranslationRequest request, CancellationToken ct)
    {
        Calls++;
        LastRequest = request;
        if (OnTranslate is not null)
        {
            await OnTranslate(ct);
        }

        ct.ThrowIfCancellationRequested();
        if (ExceptionToThrow is not null)
        {
            throw ExceptionToThrow;
        }

        return Response;
    }
}

internal sealed class RecordingProgress<T> : IProgress<T>
{
    public List<T> Values { get; } = [];

    public void Report(T value) => Values.Add(value);
}
