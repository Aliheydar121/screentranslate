using System.Runtime.InteropServices;

namespace ScreenTranslate.App.Platform;

public static class ClipboardHelper
{
    /// <summary>Copies text to the clipboard, retrying briefly when another app holds the clipboard open.</summary>
    public static bool TrySetText(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return false;
        }

        try
        {
            Clipboard.SetDataObject(text, copy: true, retryTimes: 5, retryDelay: 100);
            return true;
        }
        catch (ExternalException)
        {
            return false;
        }
    }
}
