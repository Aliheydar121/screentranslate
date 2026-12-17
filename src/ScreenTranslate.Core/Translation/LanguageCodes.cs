namespace ScreenTranslate.Core.Translation;

public sealed record OcrLanguage(string Code, string OcrCode, string DeepLSourceCode, string DisplayName);

public sealed record TargetLanguage(string DeepLCode, string DisplayName);

/// <summary>Single mapping table between internal codes, Tesseract traineddata codes and DeepL language codes.</summary>
public static class LanguageCodes
{
    public static IReadOnlyList<OcrLanguage> OcrLanguages { get; } =
    [
        new("en", "eng", "EN", "English"),
        new("ru", "rus", "RU", "Russian"),
        new("el", "ell", "EL", "Greek"),
    ];

    public static IReadOnlyList<TargetLanguage> TargetLanguages { get; } =
    [
        new("EN-US", "English (US)"),
        new("EN-GB", "English (UK)"),
        new("DE", "German"),
        new("FR", "French"),
        new("ES", "Spanish"),
        new("IT", "Italian"),
        new("PT-BR", "Portuguese (Brazil)"),
        new("PT-PT", "Portuguese (Portugal)"),
        new("NL", "Dutch"),
        new("PL", "Polish"),
        new("RU", "Russian"),
        new("UK", "Ukrainian"),
        new("EL", "Greek"),
        new("TR", "Turkish"),
        new("CS", "Czech"),
        new("DA", "Danish"),
        new("FI", "Finnish"),
        new("NO", "Norwegian"),
        new("SV", "Swedish"),
        new("RO", "Romanian"),
        new("HU", "Hungarian"),
        new("SK", "Slovak"),
        new("SL", "Slovenian"),
        new("BG", "Bulgarian"),
        new("ET", "Estonian"),
        new("LV", "Latvian"),
        new("LT", "Lithuanian"),
    ];

    public static OcrLanguage? FindOcrLanguage(string? code) =>
        OcrLanguages.FirstOrDefault(l => string.Equals(l.Code, code, StringComparison.OrdinalIgnoreCase));

    public static TargetLanguage? FindTargetLanguage(string? deepLCode) =>
        TargetLanguages.FirstOrDefault(l => string.Equals(l.DeepLCode, deepLCode, StringComparison.OrdinalIgnoreCase));

    /// <summary>Maps an internal OCR language code ("en") to Tesseract's traineddata code ("eng"), or null when unknown.</summary>
    public static string? TryToOcrCode(string? code) => FindOcrLanguage(code)?.OcrCode;

    /// <summary>Maps an internal OCR language code ("en") to DeepL's source_lang code ("EN"), or null when unknown.</summary>
    public static string? TryToDeepLSourceCode(string? code) => FindOcrLanguage(code)?.DeepLSourceCode;

    public static bool IsKnownTargetLanguage(string? deepLCode) => FindTargetLanguage(deepLCode) is not null;

    public static string DisplayNameForTarget(string? deepLCode) => FindTargetLanguage(deepLCode)?.DisplayName ?? deepLCode ?? string.Empty;
}
