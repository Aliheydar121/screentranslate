using ScreenTranslate.App.Platform;
using ScreenTranslate.Tests.Support;

namespace ScreenTranslate.Tests.Unit;

public class NativeLibraryProvisionerTests
{
    [Fact]
    public void EnsureProvisioned_ExtractsBothNativeLibraries()
    {
        using var temp = new TempDirectory();
        var provisioner = new NativeLibraryProvisioner(temp.Path);

        provisioner.EnsureProvisioned();

        foreach (var file in NativeLibraryProvisioner.BundledFiles)
        {
            var info = new FileInfo(Path.Combine(temp.Path, file));
            Assert.True(info.Exists, $"Missing extracted native library {file}");
            Assert.True(info.Length > 1_000_000, $"{file} is unexpectedly small ({info.Length} bytes)");
        }
    }

    [Fact]
    public void EnsureProvisioned_IsIdempotent_AndRestoresTruncatedFile()
    {
        using var temp = new TempDirectory();
        var provisioner = new NativeLibraryProvisioner(temp.Path);
        provisioner.EnsureProvisioned();
        var path = Path.Combine(temp.Path, "tesseract55.dll");
        var expectedLength = new FileInfo(path).Length;
        var firstWrite = File.GetLastWriteTimeUtc(path);
        File.WriteAllBytes(path, [1, 2, 3]);

        Thread.Sleep(50);
        provisioner.EnsureProvisioned();

        Assert.Equal(expectedLength, new FileInfo(path).Length);
        Assert.True(File.GetLastWriteTimeUtc(path) > firstWrite);
    }

    [Fact]
    public void NativeLibraries_AreEmbeddedResources()
    {
        var assembly = typeof(NativeLibraryProvisioner).Assembly;
        foreach (var file in NativeLibraryProvisioner.BundledFiles)
        {
            Assert.NotNull(assembly.GetManifestResourceInfo("native." + file));
        }
    }
}
