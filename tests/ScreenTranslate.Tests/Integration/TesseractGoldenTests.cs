using System.Drawing;
using ScreenTranslate.Core.Imaging;
using ScreenTranslate.Core.Ocr;
using ScreenTranslate.Tests.Support;
using Xunit.Abstractions;

namespace ScreenTranslate.Tests.Integration;

/// <summary>
/// Runs the real preprocessing + Tesseract pipeline against the golden screenshot corpus.
/// Gate from the spec: at least 95% word accuracy on clean fixtures. Thresholds are per fixture;
/// the default is zero word errors — lower a threshold only with a documented reason.
/// </summary>
[Collection("tesseract")]
[Trait("Category", "Integration")]
public class TesseractGoldenTests
{
    private readonly TessdataFixture _tessdata;
    private readonly ITestOutputHelper _output;

    public TesseractGoldenTests(TessdataFixture tessdata, ITestOutputHelper output)
    {
        _tessdata = tessdata;
        _output = output;
    }

    public static IEnumerable<object[]> FixtureNames() => Fixtures.Names.Select(name => new object[] { name });

    [Theory]
    [MemberData(nameof(FixtureNames))]
    public async Task Ocr_Reads_Fixture_Within_Word_Error_Budget(string name)
    {
        var language = Fixtures.LanguageFor(name);
        var expected = Fixtures.ExpectedText(name);
        using var source = new Bitmap(Fixtures.ImagePath(name));
        using var preprocessed = new ImagePreprocessor().Process(source);
        using var engine = _tessdata.CreateEngine();

        var result = await engine.RecognizeAsync(preprocessed, language, CancellationToken.None);
        var actual = OcrTextNormalizer.Normalize(result.Text);
        var wordCount = WordErrorRate.Tokenize(expected).Length;
        var errors = WordErrorRate.CountErrors(expected, actual);
        var allowed = AllowedErrors(name);

        _output.WriteLine($"[{name}] lang={language} scale={preprocessed.ScaleFactor}x lines={result.LineCount} confidence={result.MeanConfidence:F2} errors={errors}/{wordCount}");
        _output.WriteLine("  expected: " + expected.Replace("\n", " / "));
        _output.WriteLine("  actual:   " + actual.Replace("\n", " / "));

        Assert.True(
            errors <= allowed,
            $"'{name}': {errors} word error(s), allowed {allowed}. Expected: {expected.Replace("\n", " / ")} | Actual: {actual.Replace("\n", " / ")}");
    }

    private static int AllowedErrors(string fixtureName) => fixtureName switch
    {
        _ => 0,
    };
}
