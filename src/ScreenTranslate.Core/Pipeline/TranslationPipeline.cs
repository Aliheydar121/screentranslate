using System.Diagnostics;
using System.Drawing;
using ScreenTranslate.Core.Abstractions;
using ScreenTranslate.Core.Imaging;
using ScreenTranslate.Core.Ocr;
using ScreenTranslate.Core.Translation;

namespace ScreenTranslate.Core.Pipeline;

/// <summary>
/// Orchestrates preprocess -> OCR -> normalize -> translate. Every expected failure is mapped onto a
/// <see cref="TranslationPipelineResult"/> with a <see cref="PipelineErrorCode"/>; only programming errors escape.
/// </summary>
public sealed class TranslationPipeline
{
    private readonly IImagePreprocessor _preprocessor;
    private readonly IOcrEngine _ocrEngine;
    private readonly ITranslationProvider _translator;

    public TranslationPipeline(IImagePreprocessor preprocessor, IOcrEngine ocrEngine, ITranslationProvider translator)
    {
        _preprocessor = preprocessor ?? throw new ArgumentNullException(nameof(preprocessor));
        _ocrEngine = ocrEngine ?? throw new ArgumentNullException(nameof(ocrEngine));
        _translator = translator ?? throw new ArgumentNullException(nameof(translator));
    }

    /// <summary>
    /// Full image path: preprocess, OCR, normalize, translate. The caller keeps ownership of <paramref name="region"/>.
    /// </summary>
    public async Task<TranslationPipelineResult> TranslateImageAsync(
        Bitmap region,
        PipelineOptions options,
        IProgress<PipelineStage>? progress = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(region);
        ArgumentNullException.ThrowIfNull(options);

        var total = Stopwatch.StartNew();
        ProcessedImage? processed = null;
        try
        {
            if (ct.IsCancellationRequested)
            {
                return Failure(PipelineErrorCode.Cancelled, "Translation was cancelled.", total);
            }

            progress?.Report(PipelineStage.Preprocess);
            var stage = Stopwatch.StartNew();
            try
            {
                processed = await Task.Run(() => _preprocessor.Process(region), ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return Failure(PipelineErrorCode.Cancelled, "Translation was cancelled.", total);
            }
            catch (Exception)
            {
                return Failure(
                    PipelineErrorCode.Unexpected,
                    "The selected region could not be prepared for OCR.",
                    total,
                    preprocessMs: stage.ElapsedMilliseconds);
            }

            var preprocessMs = stage.ElapsedMilliseconds;
            if (ct.IsCancellationRequested)
            {
                return Failure(PipelineErrorCode.Cancelled, "Translation was cancelled.", total, preprocessMs);
            }

            progress?.Report(PipelineStage.Ocr);
            stage.Restart();
            OcrResult ocrResult;
            try
            {
                ocrResult = await _ocrEngine.RecognizeAsync(processed, options.SourceOcrLanguage, ct).ConfigureAwait(false);
            }
            catch (OcrException ex)
            {
                var isUnavailable = ex.Code == OcrErrorCode.LanguageUnavailable;
                return Failure(
                    isUnavailable ? PipelineErrorCode.OcrLanguageUnavailable : PipelineErrorCode.OcrFailed,
                    isUnavailable
                        ? "OCR data for the selected source language is not available."
                        : "OCR failed while reading the selected region.",
                    total,
                    preprocessMs,
                    ocrMs: stage.ElapsedMilliseconds);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                return Failure(PipelineErrorCode.Cancelled, "Translation was cancelled.", total, preprocessMs, ocrMs: stage.ElapsedMilliseconds);
            }
            catch (Exception)
            {
                return Failure(
                    PipelineErrorCode.OcrFailed,
                    "OCR failed while reading the selected region.",
                    total,
                    preprocessMs,
                    ocrMs: stage.ElapsedMilliseconds);
            }

            var ocrMs = stage.ElapsedMilliseconds;
            var sourceText = OcrTextNormalizer.Normalize(ocrResult.Text);
            if (!OcrTextNormalizer.HasMeaningfulText(sourceText))
            {
                return Failure(
                    PipelineErrorCode.NoTextDetected,
                    "No text was found in the selected region.",
                    total,
                    preprocessMs,
                    ocrMs);
            }

            return await TranslateCoreAsync(sourceText, options, progress, ct, total, preprocessMs, ocrMs).ConfigureAwait(false);
        }
        finally
        {
            processed?.Dispose();
        }
    }

    /// <summary>Text-only path (Re-translate): skips preprocessing and OCR and translates the given text directly.</summary>
    public Task<TranslationPipelineResult> TranslateTextAsync(
        string text,
        PipelineOptions options,
        IProgress<PipelineStage>? progress = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(options);

        var total = Stopwatch.StartNew();
        var sourceText = (text ?? string.Empty).Trim();
        if (sourceText.Length == 0)
        {
            return Task.FromResult(Failure(PipelineErrorCode.InvalidInput, "There is no text to translate.", total));
        }

        return TranslateCoreAsync(sourceText, options, progress, ct, total, preprocessMs: 0, ocrMs: 0);
    }

    private async Task<TranslationPipelineResult> TranslateCoreAsync(
        string sourceText,
        PipelineOptions options,
        IProgress<PipelineStage>? progress,
        CancellationToken ct,
        Stopwatch total,
        long preprocessMs,
        long ocrMs)
    {
        if (ct.IsCancellationRequested)
        {
            return Failure(PipelineErrorCode.Cancelled, "Translation was cancelled.", total, preprocessMs, ocrMs, sourceText: sourceText);
        }

        progress?.Report(PipelineStage.Translate);
        var stage = Stopwatch.StartNew();
        try
        {
            var request = new TranslationRequest(
                sourceText,
                LanguageCodes.TryToDeepLSourceCode(options.SourceOcrLanguage),
                options.TargetLanguage);

            var response = await _translator.TranslateAsync(request, ct).ConfigureAwait(false);
            stage.Stop();

            return new TranslationPipelineResult
            {
                IsSuccess = true,
                SourceText = sourceText,
                TranslatedText = response.TranslatedText,
                DetectedSourceLanguage = response.DetectedSourceLanguage,
                Timings = new PipelineTimings
                {
                    PreprocessMs = preprocessMs,
                    OcrMs = ocrMs,
                    TranslateMs = stage.ElapsedMilliseconds,
                    TotalMs = total.ElapsedMilliseconds,
                },
            };
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return Failure(PipelineErrorCode.Cancelled, "Translation was cancelled.", total, preprocessMs, ocrMs, stage.ElapsedMilliseconds, sourceText);
        }
        catch (TranslationProviderException ex)
        {
            return Failure(MapTranslationError(ex.Code), ex.Message, total, preprocessMs, ocrMs, stage.ElapsedMilliseconds, sourceText);
        }
        catch (Exception)
        {
            return Failure(
                PipelineErrorCode.Unexpected,
                "Something went wrong during translation. Check the log for details.",
                total,
                preprocessMs,
                ocrMs,
                stage.ElapsedMilliseconds,
                sourceText);
        }
    }

    private static PipelineErrorCode MapTranslationError(TranslationErrorCode code) => code switch
    {
        TranslationErrorCode.MissingApiKey => PipelineErrorCode.MissingApiKey,
        TranslationErrorCode.InvalidInput => PipelineErrorCode.InvalidInput,
        TranslationErrorCode.InvalidApiKey => PipelineErrorCode.InvalidApiKey,
        TranslationErrorCode.QuotaExceeded => PipelineErrorCode.QuotaExceeded,
        TranslationErrorCode.RateLimited => PipelineErrorCode.RateLimited,
        TranslationErrorCode.NetworkUnavailable => PipelineErrorCode.NetworkUnavailable,
        TranslationErrorCode.Timeout => PipelineErrorCode.Timeout,
        TranslationErrorCode.ServiceUnavailable => PipelineErrorCode.ServiceUnavailable,
        _ => PipelineErrorCode.Unexpected,
    };

    private static TranslationPipelineResult Failure(
        PipelineErrorCode code,
        string message,
        Stopwatch total,
        long preprocessMs = 0,
        long ocrMs = 0,
        long translateMs = 0,
        string? sourceText = null)
    {
        return new TranslationPipelineResult
        {
            IsSuccess = false,
            SourceText = sourceText,
            Error = new PipelineError(code, message),
            Timings = new PipelineTimings
            {
                PreprocessMs = preprocessMs,
                OcrMs = ocrMs,
                TranslateMs = translateMs,
                TotalMs = total.ElapsedMilliseconds,
            },
        };
    }
}
