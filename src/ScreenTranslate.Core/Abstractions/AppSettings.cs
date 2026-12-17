using System.Text.Json.Serialization;

namespace ScreenTranslate.Core.Abstractions;

/// <summary>Persisted user settings. The API key is stored DPAPI-encrypted in <see cref="ProtectedApiKey"/>.</summary>
public sealed record AppSettings
{
    public int SchemaVersion { get; init; } = 1;
    public string SourceOcrLanguage { get; init; } = "en";
    public string TargetLanguage { get; init; } = "DE";
    public bool AutoCopy { get; init; } = true;
    public string ProtectedApiKey { get; init; } = "";
    public string Hotkey { get; init; } = "Ctrl+Alt+T";
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(AppSettings))]
public sealed partial class AppSettingsJsonContext : JsonSerializerContext
{
}
