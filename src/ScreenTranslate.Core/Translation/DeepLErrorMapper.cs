using System.Net;

namespace ScreenTranslate.Core.Translation;

/// <summary>Maps DeepL HTTP status codes onto <see cref="TranslationProviderException"/>s.</summary>
internal static class DeepLErrorMapper
{
    private const int QuotaExceededStatus = 456; // DeepL-specific: character quota for the billing period used up

    public static bool IsRetryable(HttpStatusCode statusCode)
    {
        var code = (int)statusCode;
        return code == 429 || code >= 500;
    }

    public static TranslationProviderException FromStatusCode(HttpStatusCode statusCode)
    {
        return (int)statusCode switch
        {
            400 => new TranslationProviderException(
                TranslationErrorCode.InvalidInput,
                "DeepL rejected the text (empty, too long, or an unsupported language pair)."),
            403 => new TranslationProviderException(
                TranslationErrorCode.InvalidApiKey,
                "DeepL rejected the API key. Check it in Settings."),
            413 => new TranslationProviderException(
                TranslationErrorCode.InvalidInput,
                "The selected text is too large to translate."),
            429 => new TranslationProviderException(
                TranslationErrorCode.RateLimited,
                "DeepL is rate-limiting requests. Try again in a moment."),
            QuotaExceededStatus => new TranslationProviderException(
                TranslationErrorCode.QuotaExceeded,
                "The DeepL character quota for this billing period is used up."),
            _ => new TranslationProviderException(
                TranslationErrorCode.ServiceUnavailable,
                "DeepL is temporarily unavailable. Try again shortly."),
        };
    }
}
