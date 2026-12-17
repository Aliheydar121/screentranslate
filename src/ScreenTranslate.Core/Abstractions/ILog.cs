namespace ScreenTranslate.Core.Abstractions;

/// <summary>
/// Minimal local logger. Implementations must never crash the app and must never be given
/// recognized text, translated text or API keys.
/// </summary>
public interface ILog
{
    void Info(string message);
    void Warn(string message);
    void Error(string message, Exception? exception = null);
}
