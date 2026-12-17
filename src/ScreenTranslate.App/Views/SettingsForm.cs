using System.Diagnostics;
using ScreenTranslate.App.Platform;
using ScreenTranslate.Core.Abstractions;
using ScreenTranslate.Core.Translation;

namespace ScreenTranslate.App.Views;

/// <summary>Modal settings dialog: OCR language, target language, DeepL API key (DPAPI), auto-copy.</summary>
internal sealed class SettingsForm : Form
{
    private const string DeepLApiUrl = "https://www.deepl.com/pro-api";

    private readonly ISettingsStore _settingsStore;
    private readonly ISecretStore _secretStore;
    private readonly ComboBox _sourceLanguageBox;
    private readonly ComboBox _targetLanguageBox;
    private readonly TextBox _apiKeyBox;
    private readonly CheckBox _autoCopyBox;

    public SettingsForm(ISettingsStore settingsStore, ISecretStore secretStore)
    {
        _settingsStore = settingsStore ?? throw new ArgumentNullException(nameof(settingsStore));
        _secretStore = secretStore ?? throw new ArgumentNullException(nameof(secretStore));
        var settings = _settingsStore.Load();

        Text = "ScreenTranslate Settings";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterScreen;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(480, 292);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 7,
            Padding = new Padding(14, 12, 14, 10),
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150f));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        for (var i = 0; i < 5; i++)
        {
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        }

        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f)); // spacer
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));      // buttons

        _sourceLanguageBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 6) };
        foreach (var language in LanguageCodes.OcrLanguages)
        {
            _sourceLanguageBox.Items.Add(new Option<OcrLanguage>(language, language.DisplayName));
        }

        SelectOption<OcrLanguage>(_sourceLanguageBox, language => language.Code == settings.SourceOcrLanguage);

        _targetLanguageBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 6) };
        foreach (var language in LanguageCodes.TargetLanguages)
        {
            _targetLanguageBox.Items.Add(new Option<TargetLanguage>(language, language.DisplayName));
        }

        SelectOption<TargetLanguage>(_targetLanguageBox, language => string.Equals(language.DeepLCode, settings.TargetLanguage, StringComparison.OrdinalIgnoreCase));

        _apiKeyBox = new TextBox
        {
            UseSystemPasswordChar = true,
            Dock = DockStyle.Fill,
            Margin = new Padding(0, 4, 0, 6),
            PlaceholderText = "Paste your DeepL API key (Free keys end with :fx)",
            Text = _secretStore.GetApiKey() ?? string.Empty,
        };

        _autoCopyBox = new CheckBox
        {
            Text = "Copy translation to clipboard automatically",
            AutoSize = true,
            Checked = settings.AutoCopy,
            Margin = new Padding(0, 8, 0, 0),
        };

        var link = new LinkLabel
        {
            Text = "Get a free DeepL API key",
            AutoSize = true,
            Margin = new Padding(0, 0, 0, 2),
        };
        link.LinkClicked += (_, _) => OpenUrl(DeepLApiUrl);

        layout.Controls.Add(CreateLabel("OCR source language"), 0, 0);
        layout.Controls.Add(_sourceLanguageBox, 1, 0);
        layout.Controls.Add(CreateLabel("Target language"), 0, 1);
        layout.Controls.Add(_targetLanguageBox, 1, 1);
        layout.Controls.Add(CreateLabel("DeepL API key"), 0, 2);
        layout.Controls.Add(_apiKeyBox, 1, 2);
        layout.Controls.Add(link, 0, 3);
        layout.SetColumnSpan(link, 2);
        layout.Controls.Add(_autoCopyBox, 0, 4);
        layout.SetColumnSpan(_autoCopyBox, 2);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            AutoSize = true,
            WrapContents = false,
            Margin = Padding.Empty,
        };
        var okButton = new Button { Text = "OK", AutoSize = true, MinimumSize = new Size(84, 28) };
        var cancelButton = new Button { Text = "Cancel", AutoSize = true, MinimumSize = new Size(84, 28), DialogResult = DialogResult.Cancel };
        buttons.Controls.Add(okButton);
        buttons.Controls.Add(cancelButton);
        layout.Controls.Add(buttons, 0, 6);
        layout.SetColumnSpan(buttons, 2);

        Controls.Add(layout);
        AcceptButton = okButton;
        CancelButton = cancelButton;
        okButton.Click += (_, _) => SaveAndClose();
    }

    private static Label CreateLabel(string text) => new()
    {
        Text = text,
        AutoSize = true,
        Anchor = AnchorStyles.Left,
        Margin = new Padding(0, 6, 6, 6),
    };

    private static void SelectOption<T>(ComboBox box, Func<T, bool> predicate)
    {
        foreach (var item in box.Items)
        {
            if (item is Option<T> option && predicate(option.Value))
            {
                box.SelectedItem = item;
                return;
            }
        }

        if (box.Items.Count > 0)
        {
            box.SelectedIndex = 0;
        }
    }

    private static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            MessageBox.Show("Could not open the browser. Visit " + url, "ScreenTranslate", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    private void SaveAndClose()
    {
        var source = (_sourceLanguageBox.SelectedItem as Option<OcrLanguage>)?.Value.Code ?? "en";
        var target = (_targetLanguageBox.SelectedItem as Option<TargetLanguage>)?.Value.DeepLCode ?? "DE";

        try
        {
            var current = _settingsStore.Load();
            var updated = current with
            {
                SourceOcrLanguage = source,
                TargetLanguage = target,
                AutoCopy = _autoCopyBox.Checked,
            };

            var typedKey = _apiKeyBox.Text.Trim();
            var existingKey = _secretStore.GetApiKey() ?? string.Empty;
            if (!string.Equals(typedKey, existingKey, StringComparison.Ordinal))
            {
                updated = updated with { ProtectedApiKey = DpapiSecretStore.ProtectKey(typedKey) };
            }

            _settingsStore.Save(updated);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, "Settings could not be saved: " + ex.Message, "ScreenTranslate", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        DialogResult = DialogResult.OK;
        Close();
    }

    private sealed record Option<T>(T Value, string Label)
    {
        public override string ToString() => Label;
    }
}
