using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using ScreenTranslate.Core.Abstractions;
using ScreenTranslate.Core.Imaging;
using ScreenTranslate.Core.Translation;
using TesseractOCR;
using TesseractOCR.Enums;
using PixImage = TesseractOCR.Pix.Image;

namespace ScreenTranslate.Core.Ocr;

/// <summary>
/// Tesseract 5 behind <see cref="IOcrEngine"/>. One native engine is kept alive for the active language
/// (switching language disposes and recreates it) and all recognition is serialized because Tesseract
/// handles are not thread-safe.
/// </summary>
public sealed class TesseractOcrEngine : IOcrEngine
{
    private readonly string _tessdataDirectory;
    private readonly TesseractConfig _config;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private Engine? _engine;
    private string? _engineOcrCode;
    private bool _disposed;

    /// <param name="tessdataDirectory">Directory that directly contains eng/rus/ell .traineddata files.</param>
    /// <param name="config">Tesseract parameters; defaults to <see cref="TesseractConfig.Default"/>.</param>
    /// <param name="nativeLibraryDirectory">
    /// Directory containing tesseract55.dll and leptonica-1.87.0.dll. Required for single-file publishes, where the
    /// wrapper's loader cannot find bundled native libraries on its own; null keeps the loader's default search.
    /// </param>
    public TesseractOcrEngine(string tessdataDirectory, TesseractConfig? config = null, string? nativeLibraryDirectory = null)
    {
        if (string.IsNullOrWhiteSpace(tessdataDirectory))
        {
            throw new ArgumentException("Tessdata directory is required.", nameof(tessdataDirectory));
        }

        _tessdataDirectory = tessdataDirectory;
        _config = config ?? TesseractConfig.Default;

        if (!string.IsNullOrWhiteSpace(nativeLibraryDirectory))
        {
            TesseractOCR.InteropDotNet.LibraryLoader.Instance.CustomSearchPath = nativeLibraryDirectory;
        }
    }

    public bool IsLanguageAvailable(string languageCode)
    {
        var ocrCode = LanguageCodes.TryToOcrCode(languageCode);
        return ocrCode is not null && File.Exists(Path.Combine(_tessdataDirectory, ocrCode + ".traineddata"));
    }

    public async Task<OcrResult> RecognizeAsync(ProcessedImage image, string languageCode, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(image);
        ct.ThrowIfCancellationRequested();

        var ocrCode = LanguageCodes.TryToOcrCode(languageCode);
        if (ocrCode is null || !IsLanguageAvailable(languageCode))
        {
            throw new OcrException(OcrErrorCode.LanguageUnavailable, $"OCR data for language '{languageCode}' is not available.");
        }

        var png = EncodePng(image.Bitmap);

        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            ct.ThrowIfCancellationRequested();

            // The native call is synchronous and cannot be cancelled mid-recognition, so it runs on a pool thread.
            return await Task.Run(() => RecognizeCore(png, ocrCode), CancellationToken.None).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Initializes the engine and runs one tiny recognition so the first real capture does not pay
    /// initialization cost. Safe to call from a background thread at startup.
    /// </summary>
    public void WarmUp(string languageCode)
    {
        var ocrCode = LanguageCodes.TryToOcrCode(languageCode)
            ?? throw new ArgumentException($"Unknown OCR language '{languageCode}'.", nameof(languageCode));

        _gate.Wait();
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var engine = EnsureEngine(ocrCode);
            using var bitmap = new Bitmap(160, 48, PixelFormat.Format24bppRgb);
            using (var graphics = Graphics.FromImage(bitmap))
            {
                graphics.Clear(Color.White);
                graphics.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                using var font = new Font("Segoe UI", 16f, FontStyle.Regular, GraphicsUnit.Pixel);
                graphics.DrawString("warm up", font, Brushes.Black, 8f, 10f);
            }

            var png = EncodePng(bitmap);
            using var image = PixImage.LoadFromMemory(png);
            using var page = engine.Process(image, _config.PageSegMode);
            _ = page.Text;
        }
        catch (OcrException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new OcrException(OcrErrorCode.Failed, "OCR engine warm-up failed.", ex);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _gate.Wait();
        try
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            DisposeEngine();
        }
        finally
        {
            _gate.Release();
        }
    }

    private OcrResult RecognizeCore(byte[] png, string ocrCode)
    {
        try
        {
            var engine = EnsureEngine(ocrCode);
            using var image = PixImage.LoadFromMemory(png);
            using var page = engine.Process(image, _config.PageSegMode);
            var text = page.Text ?? string.Empty;
            var confidence = Convert.ToSingle(page.MeanConfidence, CultureInfo.InvariantCulture);
            var lineCount = text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length;
            return new OcrResult(text, confidence, lineCount);
        }
        catch (OcrException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new OcrException(OcrErrorCode.Failed, "OCR failed while reading the selected region.", ex);
        }
    }

    private Engine EnsureEngine(string ocrCode)
    {
        if (_engine is not null && _engineOcrCode == ocrCode)
        {
            return _engine;
        }

        DisposeEngine();
        try
        {
            var variables = new Dictionary<string, object>
            {
                ["user_defined_dpi"] = _config.UserDefinedDpi,
                ["preserve_interword_spaces"] = _config.PreserveInterwordSpaces ? "1" : "0",
            };

            _engine = new Engine(_tessdataDirectory, ocrCode, EngineMode.LstmOnly, initialValues: variables);
            _engineOcrCode = ocrCode;
            return _engine;
        }
        catch (Exception ex)
        {
            DisposeEngine();
            throw new OcrException(OcrErrorCode.Failed, $"OCR engine failed to initialize for language '{ocrCode}'.", ex);
        }
    }

    private void DisposeEngine()
    {
        try
        {
            _engine?.Dispose();
        }
        catch (Exception)
        {
            // Disposal failures of the native handle must never take the app down.
        }

        _engine = null;
        _engineOcrCode = null;
    }

    private static byte[] EncodePng(Bitmap bitmap)
    {
        using var stream = new MemoryStream();
        bitmap.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
        return stream.ToArray();
    }
}
