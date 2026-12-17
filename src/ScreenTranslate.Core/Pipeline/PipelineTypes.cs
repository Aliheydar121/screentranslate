namespace ScreenTranslate.Core.Pipeline;

public enum PipelineStage
{
    Preprocess,
    Ocr,
    Translate,
}

public enum PipelineErrorCode
{
    NoTextDetected,
    OcrLanguageUnavailable,
    OcrFailed,
    MissingApiKey,
    InvalidApiKey,
    QuotaExceeded,
    RateLimited,
    NetworkUnavailable,
    Timeout,
    ServiceUnavailable,
    Cancelled,
    InvalidInput,
    Unexpected,
}

public sealed record PipelineError(PipelineErrorCode Code, string Message);

public sealed record PipelineTimings
{
    public long PreprocessMs { get; init; }
    public long OcrMs { get; init; }
    public long TranslateMs { get; init; }
    public long TotalMs { get; init; }
}

/// <summary>Outcome of one pipeline run. Expected failures are returned here, never thrown.</summary>
public sealed record TranslationPipelineResult
{
    public bool IsSuccess { get; init; }

    /// <summary>Normalized OCR text (or the edited text for the text-only path). Preserved even when translation fails.</summary>
    public string? SourceText { get; init; }

    public string? TranslatedText { get; init; }
    public string? DetectedSourceLanguage { get; init; }
    public PipelineError? Error { get; init; }
    public PipelineTimings Timings { get; init; } = new();
}

public sealed record PipelineOptions
{
    /// <summary>Internal OCR language code: "en", "ru" or "el".</summary>
    public string SourceOcrLanguage { get; init; } = "en";

    /// <summary>DeepL target language code, e.g. "DE" or "EN-US".</summary>
    public string TargetLanguage { get; init; } = "DE";
}
