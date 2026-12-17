using ScreenTranslate.Core.Ocr;

namespace ScreenTranslate.Tests.Unit;

public class OcrTextNormalizerTests
{
    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("   \r\n\t ", "")]
    public void Normalize_NullOrWhitespace_ReturnsEmpty(string? input, string expected)
    {
        Assert.Equal(expected, OcrTextNormalizer.Normalize(input));
    }

    [Fact]
    public void Normalize_TrimsLines_AndNormalizesNewlines()
    {
        var raw = "  first line  \r\n\tsecond line\r\n";
        Assert.Equal("first line\nsecond line", OcrTextNormalizer.Normalize(raw));
    }

    [Fact]
    public void Normalize_CollapsesThreeOrMoreBlankLines_ToSingleBlankLine()
    {
        var raw = "para one\n\n\n\npara two\n  \n \npara three";
        Assert.Equal("para one\n\npara two\n\npara three", OcrTextNormalizer.Normalize(raw));
    }

    [Fact]
    public void Normalize_RemovesLeadingAndTrailingBlankLines()
    {
        var raw = "\n\n  \nHello\n\n\n";
        Assert.Equal("Hello", OcrTextNormalizer.Normalize(raw));
    }

    [Fact]
    public void Normalize_KeepsInternalSpacingWithinALine()
    {
        Assert.Equal("Cancel          Save", OcrTextNormalizer.Normalize("Cancel          Save"));
    }

    [Theory]
    [InlineData("Hello", true)]
    [InlineData("Привет", true)]
    [InlineData("Αθήνα", true)]
    [InlineData("42", true)]
    [InlineData("", false)]
    [InlineData("... --- !!!", false)]
    [InlineData(" \n ; , ", false)]
    public void HasMeaningfulText_RequiresAtLeastOneLetterOrDigit(string input, bool expected)
    {
        Assert.Equal(expected, OcrTextNormalizer.HasMeaningfulText(input));
    }
}
