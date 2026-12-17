using System.Globalization;
using System.Text;

namespace ScreenTranslate.Tests.Support;

/// <summary>Token-level edit distance used to score OCR output against expected text.</summary>
public static class WordErrorRate
{
    public static int CountErrors(string expected, string actual)
    {
        var reference = Tokenize(expected);
        var hypothesis = Tokenize(actual);
        var dp = new int[reference.Length + 1, hypothesis.Length + 1];
        for (var i = 0; i <= reference.Length; i++)
        {
            dp[i, 0] = i;
        }

        for (var j = 0; j <= hypothesis.Length; j++)
        {
            dp[0, j] = j;
        }

        for (var i = 1; i <= reference.Length; i++)
        {
            for (var j = 1; j <= hypothesis.Length; j++)
            {
                var substitution = dp[i - 1, j - 1] + (reference[i - 1] == hypothesis[j - 1] ? 0 : 1);
                dp[i, j] = Math.Min(Math.Min(dp[i - 1, j] + 1, dp[i, j - 1] + 1), substitution);
            }
        }

        return dp[reference.Length, hypothesis.Length];
    }

    /// <summary>
    /// Case-folds, applies compatibility normalization (e.g. micro sign U+00B5 → Greek mu U+03BC),
    /// normalizes final sigma, drops punctuation and collapses whitespace.
    /// </summary>
    public static string[] Tokenize(string text)
    {
        var normalized = text.Normalize(NormalizationForm.FormKC);
        var builder = new StringBuilder(normalized.Length);
        foreach (var ch in normalized)
        {
            var lower = char.ToLower(ch, CultureInfo.InvariantCulture);
            if (lower == 'ς')
            {
                lower = 'σ';
            }

            builder.Append(char.IsLetterOrDigit(lower) ? lower : ' ');
        }

        return builder.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }
}
