using System.Diagnostics;
using System.Drawing;
using ScreenTranslate.Core.Imaging;
using ScreenTranslate.Core.Ocr;
using ScreenTranslate.Tests.Support;
using Xunit.Abstractions;

namespace ScreenTranslate.Tests.Integration;

/// <summary>
/// Measures preprocess + OCR against the §8 budgets (median ≤ 350 ms, p95 ≤ 700 ms) on a warm engine.
/// Tagged Performance so it can be excluded from fast CI runs; run locally before each release.
/// </summary>
[Collection("tesseract")]
[Trait("Category", "Performance")]
public class OcrPerformanceTests
{
    private const int WarmupRunsPerFixture = 3;
    private const int MeasuredRunsPerFixture = 5;
    private const double MedianBudgetMs = 350;
    private const double P95BudgetMs = 700;

    private readonly TessdataFixture _tessdata;
    private readonly ITestOutputHelper _output;

    public OcrPerformanceTests(TessdataFixture tessdata, ITestOutputHelper output)
    {
        _tessdata = tessdata;
        _output = output;
    }

    [Fact]
    public async Task PreprocessPlusOcr_MeetsLatencyBudgets()
    {
        using var engine = _tessdata.CreateEngine();
        var samples = new List<double>();

        foreach (var name in Fixtures.Names)
        {
            var language = Fixtures.LanguageFor(name);
            using var source = new Bitmap(Fixtures.ImagePath(name));

            // Warm the engine for this language and let the JIT settle before measuring.
            for (var i = 0; i < WarmupRunsPerFixture; i++)
            {
                using var warm = new ImagePreprocessor().Process(source);
                await engine.RecognizeAsync(warm, language, CancellationToken.None);
            }

            var perFixture = new List<double>();
            for (var i = 0; i < MeasuredRunsPerFixture; i++)
            {
                var stopwatch = Stopwatch.StartNew();
                using var processed = new ImagePreprocessor().Process(source);
                await engine.RecognizeAsync(processed, language, CancellationToken.None);
                stopwatch.Stop();
                samples.Add(stopwatch.Elapsed.TotalMilliseconds);
                perFixture.Add(stopwatch.Elapsed.TotalMilliseconds);
            }

            _output.WriteLine($"{name,-24} median={Median(perFixture):F1} ms  max={perFixture.Max():F1} ms");
        }

        samples.Sort();
        var median = Median(samples);
        var p95 = Percentile(samples, 0.95);
        _output.WriteLine($"ALL samples={samples.Count} median={median:F1} ms p95={p95:F1} ms max={samples[^1]:F1} ms");

        Assert.True(median <= MedianBudgetMs, $"Median preprocess+OCR {median:F1} ms exceeds the {MedianBudgetMs} ms budget.");
        Assert.True(p95 <= P95BudgetMs, $"p95 preprocess+OCR {p95:F1} ms exceeds the {P95BudgetMs} ms budget.");
    }

    private static double Median(List<double> values)
    {
        var sorted = values.OrderBy(v => v).ToArray();
        return sorted[sorted.Length / 2];
    }

    private static double Percentile(List<double> sortedAscending, double percentile)
    {
        var index = (int)Math.Ceiling(sortedAscending.Count * percentile) - 1;
        return sortedAscending[Math.Clamp(index, 0, sortedAscending.Count - 1)];
    }
}
