namespace ScreenTranslate.Core.Translation;

public enum TranslationErrorCode
{
    MissingApiKey,
    InvalidInput,
    InvalidApiKey,
    QuotaExceeded,
    RateLimited,
    NetworkUnavailable,
    Timeout,
    ServiceUnavailable,
    Unknown,
}

/// <summary>An expected translation failure with a user-facing message. Never contains the API key.</summary>
public sealed class TranslationProviderException : Exception
{
    public TranslationProviderException(TranslationErrorCode code, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        Code = code;
    }

    public TranslationErrorCode Code { get; }
}
