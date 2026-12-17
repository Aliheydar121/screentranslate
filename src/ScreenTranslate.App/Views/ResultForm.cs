using ScreenTranslate.App.Platform;
using ScreenTranslate.Core.Pipeline;

namespace ScreenTranslate.App.Views;

/// <summary>Result window: editable source text, read-only translation, status line and actions.</summary>
internal sealed class ResultForm : Form
{
    private const string DefaultStatus = "Press Ctrl+Alt+T and drag over the text you want to translate.";

    private readonly Label _statusLabel;
    private readonly TextBox _sourceBox;
    private readonly TextBox _translationBox;
    private readonly Button _reTranslateButton;
    private readonly Button _copyButton;
    private readonly Button _settingsButton;
    private bool _busy;
    private bool _hideOnClose = true;

    public ResultForm()
    {
        Text = "ScreenTranslate";
        StartPosition = FormStartPosition.Manual;
        Size = new Size(620, 470);
        MinimumSize = new Size(480, 340);
        KeyPreview = true;

        var outer = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(10, 8, 10, 8),
        };
        outer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        outer.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
        outer.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var content = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            Margin = Padding.Empty,
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));
        content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));

        _statusLabel = new Label
        {
            AutoSize = true,
            Dock = DockStyle.Fill,
            ForeColor = Color.DimGray,
            Margin = new Padding(0, 0, 0, 6),
            Text = DefaultStatus,
        };
        content.Controls.Add(_statusLabel, 0, 0);

        content.Controls.Add(new Label { AutoSize = true, Text = "Recognized text (editable)", Margin = new Padding(0, 0, 0, 2) }, 0, 1);
        _sourceBox = new TextBox
        {
            Multiline = true,
            ScrollBars = ScrollBars.Vertical,
            Dock = DockStyle.Fill,
            AcceptsReturn = true,
            Margin = new Padding(0, 0, 0, 6),
        };
        content.Controls.Add(_sourceBox, 0, 2);

        content.Controls.Add(new Label { AutoSize = true, Text = "Translation", Margin = new Padding(0, 0, 0, 2) }, 0, 3);
        _translationBox = new TextBox
        {
            Multiline = true,
            ScrollBars = ScrollBars.Vertical,
            Dock = DockStyle.Fill,
            ReadOnly = true,
            BackColor = SystemColors.Window,
            Margin = Padding.Empty,
        };
        content.Controls.Add(_translationBox, 0, 4);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            WrapContents = false,
            Margin = new Padding(0, 8, 0, 0),
        };
        _settingsButton = new Button { Text = "Settings…", AutoSize = true, MinimumSize = new Size(88, 28) };
        _copyButton = new Button { Text = "Copy translation", AutoSize = true, MinimumSize = new Size(116, 28) };
        _reTranslateButton = new Button { Text = "Re-translate", AutoSize = true, MinimumSize = new Size(100, 28) };
        buttons.Controls.Add(_settingsButton);
        buttons.Controls.Add(_copyButton);
        buttons.Controls.Add(_reTranslateButton);

        outer.Controls.Add(content, 0, 0);
        outer.Controls.Add(buttons, 0, 1);
        Controls.Add(outer);

        _reTranslateButton.Click += (_, _) =>
        {
            var text = _sourceBox.Text;
            if (string.IsNullOrWhiteSpace(text))
            {
                SetStatus("There is no text to translate.", isError: true);
                return;
            }

            ReTranslateRequested?.Invoke(text);
        };
        _copyButton.Click += (_, _) =>
        {
            if (string.IsNullOrEmpty(_translationBox.Text))
            {
                return;
            }

            if (ClipboardHelper.TrySetText(_translationBox.Text))
            {
                SetStatus("Translation copied to clipboard.", isError: false);
            }
            else
            {
                SetStatus("The clipboard is busy. Try Copy again.", isError: true);
            }
        };
        _settingsButton.Click += (_, _) => SettingsRequested?.Invoke();
    }

    /// <summary>Lets the next close request actually close the form (used on application exit).</summary>
    public void AllowClose() => _hideOnClose = false;

    public event Action<string>? ReTranslateRequested;

    public event Action? SettingsRequested;

    public event Action? CancelRequested;

    public void PositionNearCursorOrCenter()
    {
        var area = Screen.FromPoint(Cursor.Position).WorkingArea;
        var x = Math.Max(area.Left, area.Right - Width - 24);
        var y = Math.Max(area.Top, area.Bottom - Height - 24);
        Location = new Point(x, y);
    }

    public void ShowWindow()
    {
        if (!Visible)
        {
            Show();
        }

        if (WindowState == FormWindowState.Minimized)
        {
            WindowState = FormWindowState.Normal;
        }

        Activate();
        BringToFront();
    }

    public void SetBusy(string status)
    {
        _busy = true;
        _reTranslateButton.Enabled = false;
        SetStatus(status, isError: false);
    }

    public void ShowStatus(string status, bool isError = false) => SetStatus(status, isError);

    public void ShowResult(TranslationPipelineResult result, bool copied)
    {
        _busy = false;
        _reTranslateButton.Enabled = true;

        if (result.IsSuccess)
        {
            _sourceBox.Text = result.SourceText ?? string.Empty;
            _translationBox.Text = result.TranslatedText ?? string.Empty;

            var parts = new List<string> { "DeepL" };
            if (!string.IsNullOrEmpty(result.DetectedSourceLanguage))
            {
                parts.Add("detected " + result.DetectedSourceLanguage);
            }

            if (result.Timings.OcrMs > 0)
            {
                parts.Add($"OCR {result.Timings.OcrMs} ms");
            }

            if (result.Timings.TranslateMs > 0)
            {
                parts.Add($"translated {result.Timings.TranslateMs} ms");
            }

            if (copied)
            {
                parts.Add("copied to clipboard");
            }

            SetStatus(string.Join(" · ", parts), isError: false);
            return;
        }

        if (result.Error?.Code == PipelineErrorCode.Cancelled)
        {
            SetStatus("Translation was cancelled.", isError: false);
            return;
        }

        if (result.Error?.Code == PipelineErrorCode.NoTextDetected)
        {
            _sourceBox.Text = string.Empty;
            _translationBox.Text = string.Empty;
        }
        else
        {
            if (!string.IsNullOrEmpty(result.SourceText))
            {
                _sourceBox.Text = result.SourceText;
            }

            _translationBox.Text = string.Empty;
        }

        SetStatus(result.Error?.Message ?? "Translation failed.", isError: true);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            e.Handled = true;
            if (_busy)
            {
                CancelRequested?.Invoke();
            }
            else
            {
                Hide();
            }

            return;
        }

        base.OnKeyDown(e);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_hideOnClose && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            return;
        }

        base.OnFormClosing(e);
    }

    private void SetStatus(string text, bool isError)
    {
        _statusLabel.Text = text;
        _statusLabel.ForeColor = isError ? Color.Firebrick : Color.DimGray;
    }
}
