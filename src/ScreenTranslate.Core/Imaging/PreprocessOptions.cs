namespace ScreenTranslate.Core.Imaging;

public sealed record PreprocessOptions
{
    /// <summary>Upscale factor for ordinary regions.</summary>
    public int NormalUpscale { get; init; } = 2;

    /// <summary>Upscale factor for small regions (single-line snippets) where screen fonts are tiny.</summary>
    public int SmallTextUpscale { get; init; } = 3;

    /// <summary>Regions with a height at or below this many pixels use <see cref="SmallTextUpscale"/>.</summary>
    public int SmallTextHeightThresholdPx { get; init; } = 120;

    /// <summary>Hard cap on either output dimension, to bound OCR time and memory.</summary>
    public int MaxLongSidePx { get; init; } = 4000;

    /// <summary>White margin added around the image; Tesseract recognizes more reliably with a border.</summary>
    public int BorderPx { get; init; } = 12;
}
