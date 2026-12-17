using System.Text.Json.Serialization;

namespace ScreenTranslate.Core.Translation;

internal sealed class DeepLTranslateRequest
{
    [JsonPropertyName("text")]
    public string[] Text { get; init; } = [];

    [JsonPropertyName("target_lang")]
    public string TargetLang { get; init; } = "";

    [JsonPropertyName("source_lang")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SourceLang { get; init; }
}

internal sealed class DeepLTranslateResponse
{
    [JsonPropertyName("translations")]
    public List<DeepLTranslation>? Translations { get; init; }
}

internal sealed class DeepLTranslation
{
    [JsonPropertyName("text")]
    public string? Text { get; init; }

    [JsonPropertyName("detected_source_language")]
    public string? DetectedSourceLanguage { get; init; }
}

[JsonSourceGenerationOptions(DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(DeepLTranslateRequest))]
[JsonSerializable(typeof(DeepLTranslateResponse))]
internal sealed partial class DeepLJsonContext : JsonSerializerContext
{
}
