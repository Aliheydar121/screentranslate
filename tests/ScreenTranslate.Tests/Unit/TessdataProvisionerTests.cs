using ScreenTranslate.App.Platform;
using ScreenTranslate.Tests.Support;

namespace ScreenTranslate.Tests.Unit;

public class TessdataProvisionerTests
{
    [Fact]
    public void EnsureProvisioned_ExtractsAllBundledModels()
    {
        using var temp = new TempDirectory();
        var provisioner = new TessdataProvisioner(temp.Path);

        provisioner.EnsureProvisioned();

        foreach (var file in TessdataProvisioner.BundledFiles)
        {
            var info = new FileInfo(Path.Combine(temp.Path, file));
            Assert.True(info.Exists, $"Missing extracted model {file}");
            Assert.True(info.Length > 1_000_000, $"{file} is unexpectedly small ({info.Length} bytes)");
            Assert.False(File.Exists(Path.Combine(temp.Path, file + ".tmp")));
        }
    }

    [Fact]
    public void EnsureProvisioned_IsIdempotent_AndSkipsUpToDateFiles()
    {
        using var temp = new TempDirectory();
        var provisioner = new TessdataProvisioner(temp.Path);
        provisioner.EnsureProvisioned();
        var path = Path.Combine(temp.Path, "eng.traineddata");
        var firstWrite = File.GetLastWriteTimeUtc(path);

        Thread.Sleep(50);
        provisioner.EnsureProvisioned();

        Assert.Equal(firstWrite, File.GetLastWriteTimeUtc(path));
    }

    [Fact]
    public void EnsureProvisioned_RestoresTruncatedFile()
    {
        using var temp = new TempDirectory();
        var provisioner = new TessdataProvisioner(temp.Path);
        provisioner.EnsureProvisioned();
        var path = Path.Combine(temp.Path, "rus.traineddata");
        var expectedLength = new FileInfo(path).Length;
        File.WriteAllBytes(path, [1, 2, 3]);

        provisioner.EnsureProvisioned();

        Assert.Equal(expectedLength, new FileInfo(path).Length);
    }

    [Fact]
    public void BundledModels_AreEmbeddedResources()
    {
        var assembly = typeof(TessdataProvisioner).Assembly;
        foreach (var file in TessdataProvisioner.BundledFiles)
        {
            Assert.NotNull(assembly.GetManifestResourceInfo("tessdata." + file));
        }
    }
}
