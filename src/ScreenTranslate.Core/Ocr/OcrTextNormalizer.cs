namespace ScreenTranslate.Core.Ocr;

/// <summary>Cleans raw Tesseract output into text suitable for display and translation.</summary>
public static class OcrTextNormalizer
{
    public static string Normalize(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return string.Empty;
        }

        var text = raw.Replace("\r\n", "\n").Replace('\r', '\n');
        var lines = text.Split('\n');
        var result = new List<string>(lines.Length);
        var previousWasBlank = true; // suppresses leading blank lines

        foreach (var line in lines)
        {
            var trimmed = line.Trim();
            if (trimmed.Length == 0)
            {
                if (!previousWasBlank)
                {
                    result.Add(string.Empty);
                }

                previousWasBlank = true;
                continue;
            }

            result.Add(trimmed);
            previousWasBlank = false;
        }

        while (result.Count > 0 && result[^1].Length == 0)
        {
            result.RemoveAt(result.Count - 1);
        }

        return string.Join('\n', result);
    }

    public static bool HasMeaningfulText(string? normalizedText)
    {
        if (string.IsNullOrEmpty(normalizedText))
        {
            return false;
        }

        foreach (var c in normalizedText)
        {
            if (char.IsLetterOrDigit(c))
            {
                return true;
            }
        }

        return false;
    }
}
