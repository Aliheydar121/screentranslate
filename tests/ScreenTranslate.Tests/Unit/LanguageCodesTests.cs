using ScreenTranslate.Core.Translation;

namespace ScreenTranslate.Tests.Unit;

public class LanguageCodesTests
{
    [Theory]
    [InlineData("en", "eng", "EN")]
    [InlineData("ru", "rus", "RU")]
    [InlineData("el", "ell", "EL")]
    [InlineData("EN", "eng", "EN")]
    public void OcrLanguage_MapsToTesseractAndDeepLCodes(string code, string ocrCode, string deepLCode)
    {
        Assert.Equal(ocrCode, LanguageCodes.TryToOcrCode(code));
        Assert.Equal(deepLCode, LanguageCodes.TryToDeepLSourceCode(code));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("fr")]
    [InlineData("xx")]
    public void UnknownOcrLanguage_MapsToNull(string? code)
    {
        Assert.Null(LanguageCodes.TryToOcrCode(code));
        Assert.Null(LanguageCodes.TryToDeepLSourceCode(code));
        Assert.Null(LanguageCodes.FindOcrLanguage(code));
    }

    [Fact]
    public void TargetLanguages_HaveUniqueCodesAndNoEmptyNames()
    {
        var codes = LanguageCodes.TargetLanguages.Select(l => l.DeepLCode).ToArray();
        Assert.Equal(codes.Length, codes.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.All(LanguageCodes.TargetLanguages, l => Assert.False(string.IsNullOrWhiteSpace(l.DisplayName)));
    }

    [Fact]
    public void CommonTargets_AreKnown()
    {
        Assert.True(LanguageCodes.IsKnownTargetLanguage("DE"));
        Assert.True(LanguageCodes.IsKnownTargetLanguage("EN-US"));
        Assert.True(LanguageCodes.IsKnownTargetLanguage("EL"));
        Assert.False(LanguageCodes.IsKnownTargetLanguage("XX"));
        Assert.Equal("German", LanguageCodes.DisplayNameForTarget("DE"));
        Assert.Equal("XX", LanguageCodes.DisplayNameForTarget("XX"));
    }

    [Fact]
    public void EveryOcrLanguage_HasAKnownTarget()
    {
        foreach (var language in LanguageCodes.OcrLanguages)
        {
            Assert.True(LanguageCodes.IsKnownTargetLanguage(language.DeepLSourceCode) || language.DeepLSourceCode == "EN");
        }
    }
}
