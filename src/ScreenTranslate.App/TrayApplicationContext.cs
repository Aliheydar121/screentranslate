using System.Diagnostics;
using System.Drawing.Drawing2D;
using ScreenTranslate.App.Capture;
using ScreenTranslate.App.Interop;
using ScreenTranslate.App.Platform;
using ScreenTranslate.App.Views;
using ScreenTranslate.Core.Abstractions;
using ScreenTranslate.Core.Ocr;
using ScreenTranslate.Core.Pipeline;

namespace ScreenTranslate.App;

/// <summary>
/// Owns the tray icon, global hotkey, capture sessions and the result/settings windows.
/// </summary>
internal sealed class TrayApplicationContext : ApplicationContext
{
    public const string HotkeyDisplay = "Ctrl+Alt+T";

    // After hiding the overlays and flushing DWM composition, a short settle avoids the overlay
    // ghosting into the capture on slower machines.
    private const int CaptureSettleDelayMs = 25;

    private readonly ISettingsStore _settingsStore;
    private readonly ISecretStore _secretStore;
    private readonly TranslationPipeline _pipeline;
    private readonly TesseractOcrEngine _ocrEngine;
    private readonly ILog _log;
    private readonly NotifyIcon _trayIcon;
    private readonly HotkeyWindow _hotkeyWindow;
    private readonly ResultForm _resultForm;
    private readonly List<SelectionOverlayForm> _overlays = [];
    private CancellationTokenSource? _sessionCts;
    private int _sessionId;
    private bool _selecting;
    private bool _exiting;

    public TrayApplicationContext(
        ISettingsStore settingsStore,
        ISecretStore secretStore,
        TranslationPipeline pipeline,
        TesseractOcrEngine ocrEngine,
        ILog log)
    {
        _settingsStore = settingsStore ?? throw new ArgumentNullException(nameof(settingsStore));
        _secretStore = secretStore ?? throw new ArgumentNullException(nameof(secretStore));
        _pipeline = pipeline ?? throw new ArgumentNullException(nameof(pipeline));
        _ocrEngine = ocrEngine ?? throw new ArgumentNullException(nameof(ocrEngine));
        _log = log ?? throw new ArgumentNullException(nameof(log));

        _resultForm = new ResultForm();
        _resultForm.ReTranslateRequested += OnReTranslateRequested;
        _resultForm.SettingsRequested += OpenSettings;
        _resultForm.CancelRequested += () => _sessionCts?.Cancel();
        _resultForm.PositionNearCursorOrCenter();

        var menu = new ContextMenuStrip();
        menu.Items.Add($"Translate now ({HotkeyDisplay})", null, (_, _) => BeginCaptureSession());
        menu.Items.Add("Show result window", null, (_, _) => _resultForm.ShowWindow());
        menu.Items.Add("Settings…", null, (_, _) => OpenSettings());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => ExitApplication());

        _trayIcon = new NotifyIcon
        {
            Icon = CreateTrayIcon(),
            Text = "ScreenTranslate — " + HotkeyDisplay,
            ContextMenuStrip = menu,
            Visible = true,
        };
        _trayIcon.DoubleClick += (_, _) => _resultForm.ShowWindow();

        _hotkeyWindow = new HotkeyWindow();
        _hotkeyWindow.HotkeyPressed += BeginCaptureSession;
        if (_hotkeyWindow.TryRegister(NativeMethods.ModControl | NativeMethods.ModAlt, NativeMethods.VkT))
        {
            _log.Info($"Registered global hotkey {HotkeyDisplay}.");
        }
        else
        {
            _log.Warn($"Could not register global hotkey {HotkeyDisplay}; it is probably in use by another application.");
            _trayIcon.ShowBalloonTip(
                6000,
                "ScreenTranslate",
                $"The hotkey {HotkeyDisplay} is already in use by another application. Use the tray menu to translate.",
                ToolTipIcon.Warning);
        }

        var initialLanguage = _settingsStore.Load().SourceOcrLanguage;
        _ = Task.Run(() => WarmUpEngine(initialLanguage));
    }

    private void WarmUpEngine(string languageCode)
    {
        try
        {
            var stopwatch = Stopwatch.StartNew();
            _ocrEngine.WarmUp(languageCode);
            _log.Info($"OCR engine warm for '{languageCode}' in {stopwatch.ElapsedMilliseconds} ms.");
        }
        catch (Exception ex)
        {
            _log.Error("OCR engine warm-up failed.", ex);
        }
    }

    private void BeginCaptureSession()
    {
        if (_exiting || _selecting)
        {
            return;
        }

        // A new capture supersedes any translation still in flight.
        _sessionCts?.Cancel();
        _selecting = true;

        foreach (var screen in Screen.AllScreens)
        {
            var overlay = new SelectionOverlayForm(screen.Bounds);
            overlay.RegionSelected += region => OnRegionSelected(overlay, region);
            overlay.Cancelled += () => OnSelectionCancelled(overlay);
            _overlays.Add(overlay);
        }

        foreach (var overlay in _overlays)
        {
            overlay.Show();
        }

        var cursor = Cursor.Position;
        var active = _overlays.FirstOrDefault(o => o.Bounds.Contains(cursor)) ?? _overlays[0];
        active.Activate();
    }

    private void OnSelectionCancelled(SelectionOverlayForm source)
    {
        if (!_selecting)
        {
            return;
        }

        _selecting = false;
        CloseOverlays();
    }

    private void CloseOverlays()
    {
        foreach (var overlay in _overlays.ToArray())
        {
            overlay.Hide();
            if (overlay.IsHandleCreated)
            {
                try
                {
                    // Disposing a form from inside its own mouse event handler is unsafe; let the message loop do it.
                    overlay.BeginInvoke((Action)overlay.Dispose);
                }
                catch (InvalidOperationException)
                {
                    overlay.Dispose();
                }
            }
            else
            {
                overlay.Dispose();
            }
        }

        _overlays.Clear();
    }

    private async void OnRegionSelected(SelectionOverlayForm source, Rectangle region)
    {
        if (!_selecting)
        {
            return;
        }

        _selecting = false;
        CloseOverlays();
        if (_exiting)
        {
            return;
        }

        var sessionId = ++_sessionId;
        _sessionCts?.Dispose();
        _sessionCts = new CancellationTokenSource();
        var ct = _sessionCts.Token;
        var settings = _settingsStore.Load();
        var options = new PipelineOptions
        {
            SourceOcrLanguage = settings.SourceOcrLanguage,
            TargetLanguage = settings.TargetLanguage,
        };

        _resultForm.ShowWindow();
        _resultForm.SetBusy("Recognizing text…");

        Bitmap? bitmap = null;
        try
        {
            NativeMethods.DwmFlush();
            await Task.Delay(CaptureSettleDelayMs);

            var captureWatch = Stopwatch.StartNew();
            bitmap = ScreenCaptureService.Capture(region);
            captureWatch.Stop();
            _log.Info($"Captured {region.Width}x{region.Height} region in {captureWatch.ElapsedMilliseconds} ms.");

            var progress = new Progress<PipelineStage>(stage =>
            {
                if (!_exiting && sessionId == _sessionId)
                {
                    _resultForm.ShowStatus(stage switch
                    {
                        PipelineStage.Preprocess => "Preparing image…",
                        PipelineStage.Ocr => "Recognizing text…",
                        _ => "Translating…",
                    });
                }
            });

            var result = await _pipeline.TranslateImageAsync(bitmap, options, progress, ct);
            if (_exiting || sessionId != _sessionId)
            {
                return;
            }

            var copied = result.IsSuccess
                && settings.AutoCopy
                && ClipboardHelper.TrySetText(result.TranslatedText);
            _resultForm.ShowResult(result, copied);

            if (result.IsSuccess)
            {
                _log.Info($"Pipeline ok: preprocess {result.Timings.PreprocessMs} ms, ocr {result.Timings.OcrMs} ms, translate {result.Timings.TranslateMs} ms, total {result.Timings.TotalMs} ms.");
            }
            else
            {
                _log.Warn($"Pipeline ended: {result.Error?.Code}.");
            }
        }
        catch (Exception ex)
        {
            _log.Error("Capture session failed.", ex);
            if (!_exiting && sessionId == _sessionId)
            {
                _resultForm.ShowResult(
                    new TranslationPipelineResult
                    {
                        IsSuccess = false,
                        Error = new PipelineError(PipelineErrorCode.Unexpected, "Something went wrong. Check the log for details."),
                    },
                    copied: false);
            }
        }
        finally
        {
            bitmap?.Dispose();
        }
    }

    private async void OnReTranslateRequested(string text)
    {
        if (_exiting)
        {
            return;
        }

        var sessionId = ++_sessionId;
        _sessionCts?.Dispose();
        _sessionCts = new CancellationTokenSource();
        var ct = _sessionCts.Token;
        var settings = _settingsStore.Load();
        var options = new PipelineOptions
        {
            SourceOcrLanguage = settings.SourceOcrLanguage,
            TargetLanguage = settings.TargetLanguage,
        };

        _resultForm.SetBusy("Translating…");
        try
        {
            var result = await _pipeline.TranslateTextAsync(text, options, null, ct);
            if (_exiting || sessionId != _sessionId)
            {
                return;
            }

            var copied = result.IsSuccess
                && settings.AutoCopy
                && ClipboardHelper.TrySetText(result.TranslatedText);
            _resultForm.ShowResult(result, copied);

            if (!result.IsSuccess)
            {
                _log.Warn($"Re-translate ended: {result.Error?.Code}.");
            }
        }
        catch (Exception ex)
        {
            _log.Error("Re-translate failed.", ex);
            if (!_exiting && sessionId == _sessionId)
            {
                _resultForm.ShowResult(
                    new TranslationPipelineResult
                    {
                        IsSuccess = false,
                        Error = new PipelineError(PipelineErrorCode.Unexpected, "Something went wrong. Check the log for details."),
                    },
                    copied: false);
            }
        }
    }

    private void OpenSettings()
    {
        if (_exiting)
        {
            return;
        }

        using var form = new SettingsForm(_settingsStore, _secretStore);
        if (form.ShowDialog() != DialogResult.OK)
        {
            return;
        }

        _log.Info("Settings saved.");
        var language = _settingsStore.Load().SourceOcrLanguage;
        _ = Task.Run(() => WarmUpEngine(language));
    }

    private void ExitApplication()
    {
        if (_exiting)
        {
            return;
        }

        _exiting = true;
        _log.Info("ScreenTranslate exiting.");
        try
        {
            _sessionCts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Already disposed.
        }

        _sessionCts?.Dispose();
        _sessionCts = null;

        CloseOverlays();
        _hotkeyWindow.HotkeyPressed -= BeginCaptureSession;
        _hotkeyWindow.Dispose();
        _resultForm.AllowClose();
        _resultForm.Dispose();
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        ExitThread();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !_exiting)
        {
            _exiting = true;
            try
            {
                _sessionCts?.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // Already disposed.
            }

            _sessionCts?.Dispose();
            CloseOverlays();
            _hotkeyWindow.Dispose();
            _resultForm.Dispose();
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
        }

        base.Dispose(disposing);
    }

    private static Icon CreateTrayIcon()
    {
        using var bitmap = new Bitmap(32, 32);
        using (var graphics = Graphics.FromImage(bitmap))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.Clear(Color.Transparent);
            using var background = new SolidBrush(Color.FromArgb(24, 90, 157));
            graphics.FillEllipse(background, 1, 1, 30, 30);
            using var font = new Font("Segoe UI", 17f, FontStyle.Bold, GraphicsUnit.Pixel);
            using var foreground = new SolidBrush(Color.White);
            using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            graphics.DrawString("A", font, foreground, new RectangleF(0, 0, 32, 33), format);
        }

        var handle = bitmap.GetHicon();
        try
        {
            using var temporary = Icon.FromHandle(handle);
            return (Icon)temporary.Clone();
        }
        finally
        {
            NativeMethods.DestroyIcon(handle);
        }
    }
}
