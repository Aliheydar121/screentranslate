using ScreenTranslate.App.Platform;
using ScreenTranslate.Core.Ocr;
using Xunit;

namespace ScreenTranslate.Tests.Support;

/// <summary>
/// Provisions the embedded tessdata models and native Tesseract libraries into temp folders once per
/// test collection — the same path a published single-file EXE uses.
/// </summary>
public sealed class TessdataFixture : IDisposable
{
    public TessdataFixture()
    {
        Directory = Path.Combine(Path.GetTempPath(), "st-tessdata-" + Guid.NewGuid().ToString("N"));
        NativeDirectory = Path.Combine(Path.GetTempPath(), "st-native-" + Guid.NewGuid().ToString("N"));
        new TessdataProvisioner(Directory).EnsureProvisioned();
        new NativeLibraryProvisioner(NativeDirectory).EnsureProvisioned();
    }

    public string Directory { get; }

    public string NativeDirectory { get; }

    public TesseractOcrEngine CreateEngine(TesseractConfig? config = null) => new(Directory, config, NativeDirectory);

    public void Dispose()
    {
        foreach (var directory in new[] { Directory, NativeDirectory })
        {
            try
            {
                if (System.IO.Directory.Exists(directory))
                {
                    System.IO.Directory.Delete(directory, recursive: true);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Best-effort cleanup.
            }
        }
    }
}

[CollectionDefinition("tesseract")]
public sealed class TesseractCollection : ICollectionFixture<TessdataFixture>
{
}
