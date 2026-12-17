using System.Text;
using ScreenTranslate.Core.Abstractions;

namespace ScreenTranslate.App.Platform;

/// <summary>Rolling local log file (1 MB, keep one previous file). Logging failures are swallowed.</summary>
public sealed class FileLog : ILog
{
    private const long MaxBytes = 1024 * 1024;
    private readonly string _directory;
    private readonly string _filePath;
    private readonly object _sync = new();

    public FileLog(string directory)
    {
        _directory = directory ?? throw new ArgumentNullException(nameof(directory));
        _filePath = Path.Combine(directory, "app.log");
    }

    public void Info(string message) => Write("INFO", message, null);

    public void Warn(string message) => Write("WARN", message, null);

    public void Error(string message, Exception? exception = null) => Write("ERROR", message, exception);

    private void Write(string level, string message, Exception? exception)
    {
        try
        {
            var builder = new StringBuilder();
            builder.Append(DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss.fff zzz")).Append(" [").Append(level).Append("] ").Append(message);
            if (exception is not null)
            {
                builder.AppendLine().Append("    ").Append(exception);
            }

            builder.AppendLine();

            lock (_sync)
            {
                Directory.CreateDirectory(_directory);
                RotateIfNeeded();
                File.AppendAllText(_filePath, builder.ToString(), Encoding.UTF8);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Logging must never crash the app.
        }
    }

    private void RotateIfNeeded()
    {
        var info = new FileInfo(_filePath);
        if (!info.Exists || info.Length < MaxBytes)
        {
            return;
        }

        File.Move(_filePath, Path.Combine(_directory, "app.old.log"), overwrite: true);
    }
}
