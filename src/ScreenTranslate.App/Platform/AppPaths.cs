namespace ScreenTranslate.App.Platform;

/// <summary>Well-known locations: settings under %AppData%\ScreenTranslate, caches/logs under %LocalAppData%\ScreenTranslate.</summary>
public sealed class AppPaths
{
    public AppPaths(string appDataDirectory, string localAppDataDirectory)
    {
        SettingsDirectory = Path.Combine(appDataDirectory, "ScreenTranslate");
        LocalDataDirectory = Path.Combine(localAppDataDirectory, "ScreenTranslate");
    }

    public string SettingsDirectory { get; }
    public string LocalDataDirectory { get; }
    public string SettingsFile => Path.Combine(SettingsDirectory, "settings.json");
    public string TessdataRootDirectory => Path.Combine(LocalDataDirectory, "tessdata");
    public string TessdataDirectory => Path.Combine(TessdataRootDirectory, TessdataProvisioner.DataVersion);
    public string NativeRootDirectory => Path.Combine(LocalDataDirectory, "native");
    public string NativeDirectory => Path.Combine(NativeRootDirectory, NativeLibraryProvisioner.DataVersion);
    public string LogDirectory => Path.Combine(LocalDataDirectory, "logs");

    public static AppPaths Default => new(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
}
