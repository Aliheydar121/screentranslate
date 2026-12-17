namespace ScreenTranslate.App.Platform;

/// <summary>
/// Extracts the embedded Tesseract/Leptonica native DLLs to %LocalAppData%\ScreenTranslate\native\{DataVersion}.
/// The wrapper's LibraryLoader only searches directories around the managed assembly, which does not
/// exist inside a single-file bundle — <see cref="Core.Ocr.TesseractOcrEngine"/> therefore points its
/// CustomSearchPath at this folder. Bump <see cref="DataVersion"/> when the native libraries change.
/// </summary>
public sealed class NativeLibraryProvisioner
{
    public const string DataVersion = "tess5.5.5-lept1.87.0";

    public static IReadOnlyList<string> BundledFiles { get; } = ["leptonica-1.87.0.dll", "tesseract55.dll"];

    private readonly string _nativeDirectory;

    public NativeLibraryProvisioner(AppPaths paths)
        : this(paths.NativeDirectory)
    {
    }

    public NativeLibraryProvisioner(string nativeDirectory)
    {
        _nativeDirectory = nativeDirectory ?? throw new ArgumentNullException(nameof(nativeDirectory));
    }

    public string NativeDirectory => _nativeDirectory;

    public void EnsureProvisioned(Action<string>? warn = null)
    {
        Directory.CreateDirectory(_nativeDirectory);
        var assembly = typeof(NativeLibraryProvisioner).Assembly;

        foreach (var file in BundledFiles)
        {
            using var resource = assembly.GetManifestResourceStream("native." + file);
            if (resource is null)
            {
                warn?.Invoke($"Embedded native library '{file}' is missing from the build.");
                continue;
            }

            var destination = Path.Combine(_nativeDirectory, file);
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
