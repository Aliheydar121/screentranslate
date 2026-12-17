namespace ScreenTranslate.Core.Ocr;

public enum OcrErrorCode
{
    LanguageUnavailable,
    Failed,
}

public sealed class OcrException : Exception
{
    public OcrException(OcrErrorCode code, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        Code = code;
    }

    public OcrErrorCode Code { get; }
}
