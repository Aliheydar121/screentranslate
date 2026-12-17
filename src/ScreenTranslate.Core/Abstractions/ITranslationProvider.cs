namespace ScreenTranslate.Core.Abstractions;

public sealed record TranslationRequest(string Text, string? SourceLanguageCode, string TargetLanguageCode);

public sealed record TranslationResponse(string TranslatedText, string? DetectedSourceLanguage);

public interface ITranslationProvider
{
    string Id { get; }

    /// <exception cref="Translation.TranslationProviderException">Expected provider failures (bad key, quota, network...).</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="ct"/> is cancelled.</exception>
    Task<TranslationResponse> TranslateAsync(TranslationRequest request, CancellationToken ct);
}
