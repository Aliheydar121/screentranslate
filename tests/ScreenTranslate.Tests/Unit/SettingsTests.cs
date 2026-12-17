using ScreenTranslate.App.Platform;
using ScreenTranslate.Core.Abstractions;
using ScreenTranslate.Tests.Support;

namespace ScreenTranslate.Tests.Unit;

public class SettingsTests
{
    [Fact]
    public void AppPaths_ComposesExpectedLocations()
    {
        var paths = new AppPaths(@"C:\Users\test\AppData\Roaming", @"C:\Users\test\AppData\Local");

        Assert.Equal(@"C:\Users\test\AppData\Roaming\ScreenTranslate\settings.json", paths.SettingsFile);
        Assert.Equal(@"C:\Users\test\AppData\Local\ScreenTranslate\logs", paths.LogDirectory);
        Assert.Equal(
            Path.Combine(@"C:\Users\test\AppData\Local\ScreenTranslate\tessdata", TessdataProvisioner.DataVersion),
            paths.TessdataDirectory);
    }

    [Fact]
    public void JsonSettingsStore_MissingFile_ReturnsDefaults()
    {
        using var temp = new TempDirectory();
        var store = new JsonSettingsStore(temp.Combine("settings.json"));

        var settings = store.Load();

        Assert.Equal("en", settings.SourceOcrLanguage);
        Assert.Equal("DE", settings.TargetLanguage);
        Assert.True(settings.AutoCopy);
        Assert.Equal(string.Empty, settings.ProtectedApiKey);
        Assert.Equal("Ctrl+Alt+T", settings.Hotkey);
    }

    [Fact]
    public void JsonSettingsStore_SaveThenLoad_RoundTrips_AndUsesCamelCaseJson()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("nested", "settings.json");
        var store = new JsonSettingsStore(path);
        var original = new AppSettings
        {
            SourceOcrLanguage = "ru",
            TargetLanguage = "EN-US",
            AutoCopy = false,
            ProtectedApiKey = "abc",
        };

        store.Save(original);
        var loaded = store.Load();

        Assert.Equal(original, loaded);
        var json = File.ReadAllText(path);
        Assert.Contains("\"sourceOcrLanguage\"", json, StringComparison.Ordinal);
        Assert.Contains("\"autoCopy\"", json, StringComparison.Ordinal);
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Fact]
    public void JsonSettingsStore_CorruptFile_ReturnsDefaults_AndBacksUpFile()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("settings.json");
        File.WriteAllText(path, "{ this is not valid json");
        var store = new JsonSettingsStore(path);

        var settings = store.Load();

        Assert.Equal("en", settings.SourceOcrLanguage);
        Assert.True(File.Exists(temp.Combine("settings.corrupt.json")));
        Assert.Equal("{ this is not valid json", File.ReadAllText(temp.Combine("settings.corrupt.json")));
    }

    [Fact]
    public void DpapiSecretStore_SetThenGet_RoundTrips_WithoutStoringPlaintext()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("settings.json");
        var settingsStore = new JsonSettingsStore(path);
        var secrets = new DpapiSecretStore(settingsStore);

        secrets.SetApiKey("  super-secret-key:fx  ");

        Assert.Equal("super-secret-key:fx", secrets.GetApiKey());
        var json = File.ReadAllText(path);
        Assert.DoesNotContain("super-secret-key", json, StringComparison.Ordinal);
        Assert.NotEmpty(settingsStore.Load().ProtectedApiKey);
    }

    [Fact]
    public void DpapiSecretStore_EncryptionPreservesOtherSettings()
    {
        using var temp = new TempDirectory();
        var path = temp.Combine("settings.json");
        var settingsStore = new JsonSettingsStore(path);
        settingsStore.Save(new AppSettings { SourceOcrLanguage = "el", TargetLanguage = "FR", AutoCopy = false });
        var secrets = new DpapiSecretStore(settingsStore);

        secrets.SetApiKey("key:fx");

        var settings = settingsStore.Load();
        Assert.Equal("el", settings.SourceOcrLanguage);
        Assert.Equal("FR", settings.TargetLanguage);
        Assert.False(settings.AutoCopy);
        Assert.Equal("key:fx", secrets.GetApiKey());
    }

    [Fact]
    public void DpapiSecretStore_ClearingKey_ReturnsNull()
    {
        using var temp = new TempDirectory();
        var settingsStore = new JsonSettingsStore(temp.Combine("settings.json"));
        var secrets = new DpapiSecretStore(settingsStore);

        secrets.SetApiKey("key:fx");
        secrets.SetApiKey("   ");

        Assert.Null(secrets.GetApiKey());
        Assert.Equal(string.Empty, settingsStore.Load().ProtectedApiKey);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not base64 at all !!")]
    [InlineData("QUJDREVGRw==")] // valid base64, not a DPAPI blob
    public void DpapiSecretStore_UnprotectInvalidBlob_ReturnsNull(string? blob)
    {
        Assert.Null(DpapiSecretStore.UnprotectKey(blob));
    }

    [Fact]
    public void DpapiSecretStore_ProtectThenUnprotect_RoundTrips()
    {
        var blob = DpapiSecretStore.ProtectKey("round-trip-key:fx");

        Assert.NotEqual("round-trip-key:fx", blob);
        Assert.Equal("round-trip-key:fx", DpapiSecretStore.UnprotectKey(blob));
    }
}
