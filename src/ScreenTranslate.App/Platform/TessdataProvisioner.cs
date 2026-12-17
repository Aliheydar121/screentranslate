namespace ScreenTranslate.App.Platform;

/// <summary>
/// Extracts the embedded tessdata_fast models to %LocalAppData%\ScreenTranslate\tessdata\{DataVersion}
/// on startup. Files whose size already matches are left untouched; writes are atomic (temp + rename).
/// Bump <see cref="DataVersion"/> whenever the embedded models change so stale files are replaced.
/// </summary>
public sealed class TessdataProvisioner
{
    public const string DataVersion = "fast-1";

    public static IReadOnlyList<string> BundledFiles { get; } = ["eng.traineddata", "rus.traineddata", "ell.traineddata"];

    private readonly string _tessdataDirectory;

    public TessdataProvisioner(AppPaths paths)
        : this(paths.TessdataDirectory)
    {
    }

    public TessdataProvisioner(string tessdataDirectory)
    {
        _tessdataDirectory = tessdataDirectory ?? throw new ArgumentNullException(nameof(tessdataDirectory));
    }

    public string TessdataDirectory => _tessdataDirectory;

    public void EnsureProvisioned(Action<string>? warn = null)
    {
        Directory.CreateDirectory(_tessdataDirectory);
        var assembly = typeof(TessdataProvisioner).Assembly;

        foreach (var file in BundledFiles)
        {
            using var resource = assembly.GetManifestResourceStream("tessdata." + file);
            if (resource is null)
            {
                warn?.Invoke($"Embedded OCR data '{file}' is missing from the build.");
                continue;
            }

            var destination = Path.Combine(_tessdataDirectory, file);
            var info = new FileInfo(destination);
            if (info.Exists && info.Length == resource.Length)
            {
                continue;
            }

            var temp = destination + ".tmp";
            using (var output = File.Create(temp))
            {
                resource.CopyTo(output);
            }

            File.Move(temp, destination, overwrite: true);
        }
    }
}
