using ScreenTranslate.Core.Imaging;

namespace ScreenTranslate.Core.Abstractions;

public sealed record OcrResult(string Text, float MeanConfidence, int LineCount);

public interface IOcrEngine : IDisposable
{
    /// <param name="languageCode">Internal language code: "en", "ru" or "el".</param>
    bool IsLanguageAvailable(string languageCode);

    Task<OcrResult> RecognizeAsync(ProcessedImage image, string languageCode, CancellationToken ct);
}
