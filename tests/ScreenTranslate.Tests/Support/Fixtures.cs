using System.Text;

namespace ScreenTranslate.Tests.Support;

/// <summary>Access to the golden OCR corpus copied next to the test binaries.</summary>
public static class Fixtures
{
    public static string Directory => Path.Combine(AppContext.BaseDirectory, "Fixtures");

    public static IReadOnlyList<string> Names =>
        System.IO.Directory.GetFiles(Directory, "*.png")
            .Select(Path.GetFileNameWithoutExtension)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray()!;

    /// <summary>Fixture names are prefixed with the internal language code: en_, ru_, el_.</summary>
    public static string LanguageFor(string fixtureName) => fixtureName[..2];

    public static string ImagePath(string fixtureName) => Path.Combine(Directory, fixtureName + ".png");

    public static string ExpectedText(string fixtureName) => File.ReadAllText(Path.Combine(Directory, fixtureName + ".expected.txt"), Encoding.UTF8);
}
