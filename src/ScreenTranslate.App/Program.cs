using ScreenTranslate.App.Platform;
using ScreenTranslate.Core.Abstractions;
using ScreenTranslate.Core.Imaging;
using ScreenTranslate.Core.Ocr;
using ScreenTranslate.Core.Pipeline;
using ScreenTranslate.Core.Translation;

namespace ScreenTranslate.App;

/// <summary>Composition root: the only place where concrete services are constructed and wired.</summary>
internal static class Program
{
    private const string SingleInstanceMutexName = "Local\\ScreenTranslate.SingleInstance";

    [STAThread]
    private static void Main()
    {
        using var mutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out var createdNew);
        if (!createdNew)
        {
            MessageBox.Show("ScreenTranslate is already running in the system tray.", "ScreenTranslate", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        ApplicationConfiguration.Initialize();

        var paths = AppPaths.Default;
        FileLog? log = null;
        try
        {
            log = new FileLog(paths.LogDirectory);

            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (_, e) => HandleUnhandledUiException(log, e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            {
                if (e.ExceptionObject is Exception exception)
                {
                    log.Error("Unhandled non-UI exception.", exception);
                }
            };

            log.Info("ScreenTranslate starting.");

            var tessdata = new TessdataProvisioner(paths);
            tessdata.EnsureProvisioned(message => log.Warn(message));
            var nativeLibraries = new NativeLibraryProvisioner(paths);
            nativeLibraries.EnsureProvisioned(message => log.Warn(message));

            var settingsStore = new JsonSettingsStore(paths.SettingsFile, log);
            var secretStore = new DpapiSecretStore(settingsStore);
            using var ocrEngine = new TesseractOcrEngine(tessdata.TessdataDirectory, nativeLibraryDirectory: nativeLibraries.NativeDirectory);
            using var httpClient = new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
            {
                Timeout = Timeout.InfiniteTimeSpan, // per-request timeouts are enforced by DeepLTranslator
            };
            var translator = new DeepLTranslator(() => secretStore.GetApiKey(), httpClient, log);
            var pipeline = new TranslationPipeline(new ImagePreprocessor(), ocrEngine, translator);

            using var context = new TrayApplicationContext(settingsStore, secretStore, pipeline, ocrEngine, log);
            Application.Run(context);
        }
        catch (Exception ex)
        {
            log?.Error("Fatal startup error.", ex);
            MessageBox.Show("ScreenTranslate failed to start: " + ex.Message, "ScreenTranslate", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private static void HandleUnhandledUiException(ILog log, Exception exception)
    {
        log.Error("Unhandled UI exception.", exception);
        MessageBox.Show(
            "An unexpected error occurred:\n\n" + exception.Message,
            "ScreenTranslate",
            MessageBoxButtons.OK,
            MessageBoxIcon.Error);
    }
}
