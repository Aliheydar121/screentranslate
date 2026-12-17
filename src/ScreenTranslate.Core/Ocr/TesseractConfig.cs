using TesseractOCR.Enums;

namespace ScreenTranslate.Core.Ocr;

/// <summary>
/// Tesseract parameters. Values are calibrated against the golden fixture corpus in
/// <c>tests/ScreenTranslate.Tests/Integration/TesseractGoldenTests.cs</c>; re-run that suite before changing them.
/// </summary>
public sealed record TesseractConfig
{
    /// <summary>AUTO (3) handles both single blocks and scattered UI text. Selected over SINGLE_BLOCK on the corpus.</summary>
    public PageSegMode PageSegMode { get; init; } = PageSegMode.Auto;

    /// <summary>Stops Tesseract's unreliable DPI estimation; the upscaled bitmap has no meaningful DPI of its own.</summary>
    public int UserDefinedDpi { get; init; } = 96;

    public bool PreserveInterwordSpaces { get; init; } = true;

    public static TesseractConfig Default { get; } = new();
}
