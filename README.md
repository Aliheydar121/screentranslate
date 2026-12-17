# ScreenTranslate

A lightweight Windows tray utility: press **Ctrl+Alt+T**, drag a rectangle over any text on screen, and get the recognized text and its translation in a small window.

- **OCR is fully offline** — Tesseract 5 runs locally (English, Russian, Greek).
- **Translation is online** — DeepL API using your own key (Free or Pro).
- **Single portable EXE** — no installer, no runtime to install; settings live in `%AppData%`.

## Requirements

- Windows 10 (22H2) or Windows 11, x64, 4 GB+ RAM
- Internet connection for translation
- A DeepL API key — the Free tier (500,000 characters/month) is enough for personal use: <https://www.deepl.com/pro-api>
- Microsoft Visual C++ 2015–2026 x64 runtime (present on most machines; if the app reports an OCR initialization error, install `vc_redist.x64.exe`)

## Using it

1. Run `ScreenTranslate.exe`. It starts in the system tray (blue "A" icon) and registers the global hotkey **Ctrl+Alt+T**.
2. Open **Settings…** from the tray menu or the result window and paste your DeepL API key (Free keys end with `:fx`). Choose the OCR source language (English / Russian / Greek), the target language, and whether translations are copied to the clipboard automatically.
3. Press **Ctrl+Alt+T**. The screen dims; drag a rectangle over the text you want (selection is within one monitor). `Esc` or right-click cancels.
4. The result window shows the recognized text (editable) and the translation. Use **Re-translate** after editing the source text, **Copy translation** to copy it, or just paste — a successful translation is copied automatically when that option is on.
5. Closing the result window hides it to the tray; the hotkey keeps working. Use **Exit** in the tray menu to quit.

## Privacy

- **No telemetry, no analytics, no update checks.**
- **Screenshots never touch the disk.** The captured region exists only in memory and is discarded after OCR.
- **Only the recognized text leaves your PC**, sent over HTTPS to DeepL's API for translation.
- **Your API key is encrypted at rest** with Windows DPAPI (CurrentUser scope) inside `settings.json`; it is tied to your Windows user account and is never written to logs or error messages.
- **Logs contain no content** — only lifecycle events, timings and error codes. Log files live in `%LocalAppData%\ScreenTranslate\logs`.

Data locations:

| What | Where |
|------|-------|
| Settings and encrypted API key | `%AppData%\ScreenTranslate\settings.json` |
| Extracted OCR models and native libraries (cache) | `%LocalAppData%\ScreenTranslate\tessdata\`, `…\native\` |
| Logs | `%LocalAppData%\ScreenTranslate\logs\app.log` |

Deleting the `%LocalAppData%\ScreenTranslate` folder is always safe — it is recreated on the next start.

## Building from source

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download). From the repository root:

```powershell
dotnet build ScreenTranslate.sln -c Release
dotnet test tests/ScreenTranslate.Tests -c Release --filter "Category!=Performance"   # unit + OCR integration tests
dotnet test tests/ScreenTranslate.Tests -c Release --filter "Category=Performance"   # OCR latency benchmark
pwsh tools/publish.ps1                                                               # → artifacts/publish/ScreenTranslate.exe
```

### Project layout

```
src/ScreenTranslate.Core/    Backend: pipeline, preprocessing, OCR engine, DeepL adapter, settings model
src/ScreenTranslate.App/     WinForms shell: tray, hotkey, overlay, result/settings windows, DPAPI, logging, provisioning
tests/ScreenTranslate.Tests/ xUnit unit tests + real-Tesseract golden-corpus integration and performance tests
tools/                       Publish script, fixture generator (fixtures.json → tests/.../Fixtures)
docs/QA_CHECKLIST.md         Manual release checklist
TECHNICAL_SPEC.md            Full architecture and design decisions
```

### Regenerating the OCR test corpus

The golden screenshots in `tests/ScreenTranslate.Tests/Fixtures` are generated from `tools/fixtures.json`:

```powershell
powershell -ExecutionPolicy Bypass -File tools/generate-fixtures.ps1
```

## Known limitations (v0.1 / MVP)

- Global hotkey is fixed to `Ctrl+Alt+T` (remapping planned for v0.2).
- A selection must stay within one monitor (multi-monitor setups work, cross-monitor drags do not).
- OCR languages are English, Russian and Greek.
- DeepL is the only translation provider; an internet connection is required.
- The EXE is unsigned, so Windows SmartScreen may show a warning on first run.
- No auto-update.

## Third-party components

- Tesseract OCR 5.5.5 and Leptonica 1.87.0 — Apache-2.0 / BSD-2-Clause
- `TesseractOCR` .NET wrapper 5.5.8 — Apache-2.0
- `tessdata_fast` models for English, Russian, Greek — Apache-2.0 (tesseract-ocr/tessdata_fast)
- .NET 10 runtime — MIT
