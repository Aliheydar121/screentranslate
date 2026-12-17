using System.Security.Cryptography;
using System.Text;
using ScreenTranslate.Core.Abstractions;

namespace ScreenTranslate.App.Platform;

/// <summary>
/// Encrypts the DeepL API key with Windows DPAPI (CurrentUser scope) and keeps the base64 blob in
/// settings.json. A blob that cannot be decrypted (corrupt, or copied from another Windows user)
/// is treated as "no key".
/// </summary>
public sealed class DpapiSecretStore : ISecretStore
{
    private readonly ISettingsStore _settings;

    public DpapiSecretStore(ISettingsStore settings)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
    }

    public string? GetApiKey() => UnprotectKey(_settings.Load().ProtectedApiKey);

    public void SetApiKey(string key)
    {
        var current = _settings.Load();
        _settings.Save(current with { ProtectedApiKey = ProtectKey(key) });
    }

    public static string ProtectKey(string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return string.Empty;
        }

        var bytes = ProtectedData.Protect(Encoding.UTF8.GetBytes(key.Trim()), optionalEntropy: null, DataProtectionScope.CurrentUser);
        return Convert.ToBase64String(bytes);
    }

    public static string? UnprotectKey(string? protectedKey)
    {
        if (string.IsNullOrWhiteSpace(protectedKey))
        {
            return null;
        }

        try
        {
            var bytes = ProtectedData.Unprotect(Convert.FromBase64String(protectedKey), optionalEntropy: null, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(bytes);
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            return null;
        }
    }
}
