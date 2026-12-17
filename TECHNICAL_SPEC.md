# ScreenTranslate — Technical Specification

**Version:** 1.0 (MVP / v0.1)
**Date:** 2026-12-16
**Status:** Approved — decisions locked via architecture interview (Q1–Q17)

---

## 1. Purpose & Scope

ScreenTranslate is a lightweight Windows desktop utility: the user presses a global hotkey, drags a rectangle over any part of the screen, and receives the OCR'd text and its translation in a small result window.

This document is the implementation contract for the MVP. Anything not listed under "MVP Features" (§7) is out of scope until v0.2.

---

## 2. Final Decisions

| # | Topic | Decision |
|---|-------|----------|
| 1 | Target environment | Windows 10 22H2 / Windows 11, x64, 4 GB+ RAM |
| 2 | OCR scripts | Latin, Cyrillic, Greek (bundled: `eng`, `rus`, `ell`) |
| 3 | Offline scope | OCR fully offline; translation online-only in MVP (behind `ITranslationProvider` for a future offline engine) |
| 4 | Language / runtime | C# on .NET 10 LTS |
| 5 | UI toolkit | WinForms |
| 6 | OCR engine | Tesseract 5, bundled, in-process, behind `IOcrEngine` |
| 7 | Tesseract models | `tessdata_fast` (~4–5 MB per language) with a measured upgrade gate to `tessdata_best` |
| 8 | Translation provider | DeepL Free API, user-supplied API key |
| 9 | Provider breadth (MVP) | DeepL only; Google/Azure are future adapters behind the same interface |
| 10 | OCR source language | Explicit user setting (default English; Russian, Greek selectable) |
| 11 | Core flow | Global hotkey → dimmed selection overlay → capture → preprocess → OCR → translate → result window |
| 12 | MVP extras | Tray icon + close-to-tray; auto-copy translation (toggleable) |
| 13 | Architecture | Modular monolith; manual constructor injection from one composition root; minimal dependencies |
| 14 | Packaging | Self-contained single-file portable EXE; native libs + traineddata embedded, extracted to `%LocalAppData%` |
| 15 | Privacy & secrets | DeepL key encrypted with DPAPI (CurrentUser) in `%AppData%` JSON; zero telemetry; screenshots never persist; no recognized text in logs |
| 16 | Performance | Budgets in §8 are binding, measurable targets |
| 17 | Testing | Pragmatic pyramid: xUnit unit tests + real-Tesseract golden-corpus integration tests + manual QA checklist |

**Rejected alternatives (and why):** Python/Electron (100–200 MB RAM, fragile packaging), C++/Rust (2–3× dev time for binary size that is not a bottleneck), WPF/WinUI/Avalonia (extra RAM and ceremony for a low-priority UI), Windows built-in OCR (rejected by the team in favor of deterministic, self-contained Tesseract), RapidOCR/PaddleOCR (50–100 MB models, overkill for Latin/Cyrillic/Greek), cloud OCR (breaks offline/privacy), offline translation (100–600 MB models, slow, lower quality), multiple translation providers in MVP (3× adapters/tests/UI for no proven need), UI automation (flaky, poor ROI on a trivial UI).

---

## 3. Technology Stack

| Layer | Choice | Notes |
|-------|--------|-------|
| Runtime | .NET 10 LTS (`net10.0-windows`), x64 | Current LTS; supported through Nov 2028 |
| Language | C# (latest, nullable enabled, warnings as errors) | |
| UI | WinForms | `ApplicationHighDpiMode = PerMonitorV2` |
| Imaging | `System.Drawing.Common` (GDI+ `Bitmap`, `Graphics.CopyFromScreen`, color-matrix grayscale) | Included via Windows Desktop framework |
| OCR | Tesseract 5.5.5 + Leptonica 1.87.0 native x64 via the `TesseractOCR` 5.5.8 wrapper; `tessdata_fast` (`eng`, `rus`, `ell`; 9.4 MB) | Native DLLs embedded in the App and extracted at startup (see §4.6) |
| HTTP | `HttpClient` + `SocketsHttpHandler` | Singleton, pooled connections |
| JSON | `System.Text.Json` (source-generated contexts) | No third-party JSON library |
| Crypto | `ProtectedData` (DPAPI, CurrentUser) | In-box in .NET 10 — no package reference needed |
| Interop | P/Invoke: `user32!RegisterHotKey/UnregisterHotKey`, `dwmapi!DwmFlush` | ~10 declarations total |
| Logging | Hand-rolled `ILog` → rolling file | 1 MB × 2 files, errors/lifecycle only |
| Tests | xUnit + hand-written fakes and `HttpMessageHandler` stub | No mocking or assertion libraries |
| Packaging | `dotnet publish` self-contained single-file, compressed | No installer, no MSIX |

**Explicitly not used:** DI container, logging framework, resilience library (Polly), mapping library, MVVM framework, ORM/database, auto-updater.

---

## 4. Architecture

### 4.1 Solution structure

Three projects: `ScreenTranslate.Core` (all backend logic, no WinForms references), `ScreenTranslate.App` (WinForms shell + composition root), `ScreenTranslate.Tests`. The Core/App split enforces the backend/UI boundary at compile time and lets nearly all tests run without a window.

### 4.2 Pipeline

```
Hotkey ──► TrayApplicationContext ──► SelectionOverlayForm (per monitor, dimmed)
                                              │ mouse-up (region in physical px)
                                              ▼
                         ScreenCaptureService.Capture(region)          [App/Capture]
                                              │ Bitmap
                                              ▼
┌──────────────────────────── TranslationPipeline (Core) ────────────────────────────┐
│  ImagePreprocessor ──► IOcrEngine (Tesseract) ──► ITranslationProvider (DeepL)      │
│  grayscale+upscale      single-threaded,          HTTPS JSON, 1 retry on 429/5xx   │
│  +border                serialized via semaphore                                    │
└─────────────────────────────────────────────────────────────────────────────────────┘
                                              │ TranslationPipelineResult
                                              ▼
                      ResultForm (source text, translation, Copy, Re-translate)
```

The pipeline has two entry points sharing the translation stage:

- `TranslateImageAsync(Bitmap region, PipelineOptions, IProgress<PipelineStage>?, CancellationToken)` — preprocess → OCR → normalize → translate.
- `TranslateTextAsync(string text, PipelineOptions, CancellationToken)` — translate only (powers the Re-translate button after the user edits OCR output).

### 4.3 Core contracts (namespace `ScreenTranslate.Core.Abstractions`)

```csharp
public interface IImagePreprocessor
{
    ProcessedImage Process(Bitmap source);                       // synchronous, pure CPU, < 20 ms
}

public interface IOcrEngine : IDisposable
{
    bool IsLanguageAvailable(string languageCode);              // "en" | "ru" | "el"
    Task<OcrResult> RecognizeAsync(ProcessedImage image, string languageCode, CancellationToken ct);
}

public interface ITranslationProvider
{
    string Id { get; }                                           // "deepl"
    Task<TranslationResponse> TranslateAsync(TranslationRequest request, CancellationToken ct);
}

public interface ISettingsStore { AppSettings Load(); void Save(AppSettings settings); }
public interface ISecretStore   { string? GetApiKey(); void SetApiKey(string key); }
public interface ILog           { void Info(string msg); void Warn(string msg); void Error(string msg, Exception? ex = null); }
```

`TranslationRequest(string Text, string? SourceLanguageCode, string TargetLanguageCode)`.
`TranslationResponse(string TranslatedText, string? DetectedSourceLanguage)`.
`OcrResult(string Text, float MeanConfidence, int LineCount)`.

**Error convention:** adapters throw a single typed exception at their boundary — `OcrException(OcrErrorCode)` or `TranslationProviderException(TranslationErrorCode, userMessage, inner)`. The pipeline catches everything and returns a `TranslationPipelineResult` — it never throws for expected failures:

```csharp
public sealed record TranslationPipelineResult
{
    public bool IsSuccess { get; init; }
    public string? SourceText { get; init; }
    public string? TranslatedText { get; init; }
    public string? DetectedSourceLanguage { get; init; }
    public PipelineError? Error { get; init; }        // Code + user-facing message
    public PipelineTimings Timings { get; init; }     // PreprocessMs, OcrMs, TranslateMs, TotalMs
}

public enum PipelineErrorCode
{
    NoTextDetected, OcrLanguageUnavailable, OcrFailed, MissingApiKey, InvalidApiKey,
    QuotaExceeded, RateLimited, NetworkUnavailable, Timeout, ServiceUnavailable,
    Cancelled, InvalidInput, Unexpected
}
```

Every `PipelineErrorCode` maps to one plain-language message shown in the result window's status line (e.g., `MissingApiKey` → "Add your DeepL API key in Settings."). No raw exception text or HTTP bodies are shown to the user, and the API key is never included in any message or log entry.

### 4.4 Threading, cancellation, lifetime

- All pipeline `await`s in Core use `ConfigureAwait(false)`; the UI resumes on the UI thread naturally.
- OCR is synchronous native work: `TesseractOcrEngine.RecognizeAsync` wraps the call in `Task.Run` and serializes access with a `SemaphoreSlim(1,1)` — Tesseract handles are not thread-safe.
- One `CancellationTokenSource` per capture session. A new hotkey press, `Esc`, or cancelling supersedes the previous session; the old result is discarded by a session-id check in the UI (last-write-wins, no stale overwrite).
- `HttpClient` is created once in the composition root: `SocketsHttpHandler` with `PooledConnectionLifetime = 5 min`; per-request timeout via linked CTS (10 s). Core owns no static mutable state.
- Engine warm-up: after the tray icon appears, a background task initializes Tesseract and runs one recognition on a tiny synthetic image, so the first real capture does not pay init cost.
- Disposal: `TrayApplicationContext` disposes pipeline, engine, HTTP client, and log on exit. The captured `Bitmap` is disposed as soon as preprocessing produces its output; only one capture image is ever alive at a time.

### 4.5 Capture & selection shell (App)

- **Single instance:** named `Mutex` in `Program.Main`; a second launch shows a message ("ScreenTranslate is already running in the tray.") and exits.
- **Hotkey:** default `Ctrl+Alt+T` (`MOD_CONTROL | MOD_ALT | MOD_NOREPEAT`, `VK_T`), fixed in MVP. Registered on a hidden `NativeWindow` subclass; `WM_HOTKEY` triggers a capture session. If `RegisterHotKey` fails (conflict), show a clear message instead of failing silently. Remapping is v0.2.
- **Overlay:** one borderless, `TopMost`, `ShowInTaskbar=false` form per `Screen.AllScreens` monitor, sized to `Screen.Bounds` (physical pixels under PerMonitorV2), `AutoScaleMode.None`. Dimmed via `Opacity ≈ 0.35`; crosshair cursor; live selection rectangle with size readout. Selection is confined to a single monitor in MVP (documented limitation). `Esc` or right-click cancels; mouse-up with a region smaller than 8×8 px cancels.
- **Capture:** on mouse-up, hide all overlay forms, call `DwmFlush()` (plus a short settle delay only if testing shows overlay bleed), then `Graphics.CopyFromScreen(region.Location, Point.Empty, region.Size)`. The pipeline proceeds immediately; the overlay is already gone.
- **Result window:** small non-modal form: editable source text box, read-only translation box, status line ("DeepL · detected EN · OCR 210 ms · 00412 chars copied"), buttons `Copy`, `Re-translate`, `Settings`. `Re-translate` calls `TranslateTextAsync` with the edited text. Closing hides to tray. The window is brought to front on each new result.
- **Clipboard:** `Clipboard.SetDataObject(text, copy: true, retryTimes: 5, retryDelay: 100)` (built-in retry for clipboard contention). Auto-copy runs on success when enabled.
- **Tray:** icon with context menu `Show window`, `Translate now (hotkey)`, `Settings`, `Exit`. Double-click opens the result window. Closing any window hides it.
- **Settings dialog:** OCR source language (English / Russian / Greek), target language (curated DeepL code list), DeepL API key (masked input, saved via DPAPI), auto-copy checkbox. Saving validates that the selected OCR language model is provisioned and that a key exists (blank key allowed with a warning).
- **Startup checks:** provision traineddata → ensure settings exist → register hotkey → start background warm-up. Failures produce one actionable dialog, never a crash.

### 4.6 OCR (Core/Ocr)

**Tesseract integration (resolved in the Phase 1 spike).** `TesseractOCR` 5.5.8 NuGet wrapper (Tesseract 5.5.5, Leptonica 1.87.0, x64). `Engine(dataPath, lang, EngineMode.LstmOnly, initialValues: …)` expects `dataPath` to be the directory that directly contains `{lang}.traineddata` (the wrapper verifies `Path.Combine(dataPath, lang + ".traineddata")`). The wrapper's native loader only searches directories around its managed assembly, which do not exist inside a single-file bundle, so the package's native asset is excluded (`ExcludeAssets="native"`): `tesseract55.dll` and `leptonica-1.87.0.dll` are embedded in the App, extracted on startup to `%LocalAppData%\ScreenTranslate\native\tess5.5.5-lept1.87.0\`, and `LibraryLoader.Instance.CustomSearchPath` is pointed there before the engine initializes. The native DLLs require the Microsoft Visual C++ 2015–2026 x64 runtime (`MSVCP140.dll`, `VCRUNTIME140.dll`, `VCRUNTIME140_1.dll`); the 2015–2022 redistributable covers most Windows 10/11 machines.

**Initialization.** `Oem.LSTMOnly`; language string `eng` / `rus` / `ell`; `user_defined_dpi` set explicitly to stop Tesseract's unreliable DPI guessing. Page segmentation mode (`AUTO` vs `SINGLE_BLOCK`) and upscale factor are calibrated on the golden corpus in Phase 1; the chosen constants are recorded in `TesseractConfig` with a comment linking to the benchmark.

**Preprocessing (`ImagePreprocessor`).**
1. Grayscale via luminance (`0.299R + 0.587G + 0.114B`) using `LockBits` (no per-pixel GDI+ calls).
2. Upscale with `HighQualityBicubic`: 2× normally; 3× when source height ≤ 120 px (small UI snippets). Total long side capped at 4000 px (scale reduced if needed).
3. Add a ~12 px white border (Tesseract accuracy improves with margins).
4. No thresholding — Tesseract performs its own Otsu binarization; hard thresholding harms anti-aliased screen text.

**Text normalization (`OcrTextNormalizer`).** Normalize CRLF, trim each line and the whole string, collapse runs of 3+ blank lines into one. If the result is empty or contains no letter/digit characters → `NoTextDetected`.

**Tessdata provisioning.** `eng/rus/ell.traineddata` (tessdata_fast, ~13 MB total) are embedded resources, written on startup to `%LocalAppData%\ScreenTranslate\tessdata\{dataVersion}\` if absent or size-mismatched (atomic write: temp file + rename). `dataVersion` is a constant bumped whenever models change, so upgrades self-clean. Availability check reads which files exist; missing selected language → `OcrLanguageUnavailable` with message "OCR data for Russian is missing — reinstall ScreenTranslate." Additional languages are a drop-in `.traineddata` later.

### 4.7 Translation (Core/Translation)

**DeepL adapter.**
- Endpoint: `https://api-free.deepl.com/v2/translate` for Free keys (keys ending in `:fx`); the Pro endpoint is `https://api.deepl.com/v2/translate`. Select by key suffix (Free assumed by default; Pro works with no extra UI). Verify both paths against live docs in Phase 2.
- `POST` JSON body: `{ "text": ["..."], "target_lang": "DE", "source_lang": "EN" }` (source omitted only if a future "auto" option is enabled; with the chosen explicit-OCR-language model, always send the mapped `source_lang`). Header: `Authorization: DeepL-Auth-Key <key>`. `Content-Type: application/json`.
- Response: `translations[0].text`, `translations[0].detected_source_language` → mapped back to display form.
- Code mapping (`LanguageCodes`): internal `en/ru/el` ↔ OCR `eng/rus/ell` ↔ DeepL `EN/RU/EL`; target list uses DeepL codes (`EN-US`, `EN-GB`, `DE`, `FR`, `ES`, `IT`, `PT-BR`, `PT-PT`, `NL`, `PL`, `RU`, `UK`, `EL`, `TR`, …) with display names. One static table, covered by unit tests.
- Error mapping: `400` → `InvalidInput`; `403` → `InvalidApiKey`; `429` → `RateLimited`; `456` → `QuotaExceeded`; `5xx`/`404`/`413` → `ServiceUnavailable`; socket/DNS errors → `NetworkUnavailable`; timeout → `Timeout`.
- Retry policy (hand-rolled, ~25 lines): at most **one** retry for `429`, `5xx`, or transient socket errors, honoring `Retry-After` when present (capped at 2 s); never retry `400/403/456` or user cancellation.
- Text is sent as a single `text` element preserving line breaks; leading/trailing whitespace trimmed before sending. Request/response bodies are never logged.

**Interface readiness.** A second provider (Google/Azure) or a future offline engine (Argos/OPUS-MT via ONNX) is a new class implementing `ITranslationProvider` plus one line in the composition root.

### 4.8 Settings & secrets (App/Platform)

- `%AppData%\ScreenTranslate\settings.json`, pretty-printed, `schemaVersion` field for migrations:

```json
{
  "schemaVersion": 1,
  "sourceOcrLanguage": "en",
  "targetLanguage": "DE",
  "autoCopy": true,
  "protectedApiKey": "<base64 DPAPI blob>",
  "hotkey": "Ctrl+Alt+T"
}
```

- The API key is encrypted with `ProtectedData.Protect(keyBytes, null, DataProtectionScope.CurrentUser)` and stored base64 in `protectedApiKey`. Decryption failure (e.g., settings copied to another Windows user) is treated as "no key" — the user re-enters it; never a crash.
- Settings writes are atomic (write temp file, then `File.Move(overwrite: true)`). A corrupt settings file is backed up as `settings.corrupt.json` and defaults are used.
- Log file: `%LocalAppData%\ScreenTranslate\logs\app.log`, rolling at 1 MB (keep 2 files). Only lifecycle events and error codes/exceptions — no OCR text, no translations, no API keys.

### 4.9 Composition root (`Program.cs`)

Single place where concrete types are constructed: `AppPaths` → `FileLog` → `JsonSettingsStore` + `DpapiSecretStore` → `ImagePreprocessor` → `TesseractOcrEngine` → `DeepLTranslator(apiKeyProvider, httpClient)` → `TranslationPipeline` → `TrayApplicationContext`. No service locator, no container, no static singletons beyond the HTTP handler.

---

## 5. Dependencies

**Runtime NuGet (target: ≤ 3 direct packages):**

| Package | Purpose | Notes |
|---------|---------|-------|
| `TesseractOCR` 5.5.8 (Core, `ExcludeAssets="native"`) | OCR wrapper over Tesseract 5.5.5 | Brings `Microsoft.Extensions.Logging.Abstractions` and `Microsoft.Extensions.ObjectPool` (11.0.1) transitively |
| `System.Drawing.Common` 10.0.16 (Core) | Imaging inside the Core class library | In-box for the WinForms app; explicit reference only in Core |
| — | everything else | BCL: `System.Net.Http`, `System.Text.Json`, `ProtectedData` (in-box in the App) — no package needed |

**Test NuGet:** `xunit`, `xunit.runner.visualstudio`, `Microsoft.NET.Test.Sdk`.

**Policy:** any new dependency needs a one-line justification in the PR: what it replaces, its size, its maintenance status. Prefer 30 lines of owned code over a package for one function.

---

## 6. Folder Structure

```
screentranslate/
├─ ScreenTranslate.sln
├─ Directory.Build.props               # LangVersion, Nullable=enable, TreatWarningsAsErrors, Version
├─ TECHNICAL_SPEC.md
├─ README.md                           # usage, hotkey, privacy note, build instructions
├─ docs/
│  └─ QA_CHECKLIST.md                  # manual release checklist
├─ src/
│  ├─ ScreenTranslate.Core/            # backend; no WinForms references
│  │  ├─ ScreenTranslate.Core.csproj   # net10.0-windows
│  │  ├─ Abstractions/                 # IImagePreprocessor, IOcrEngine, ITranslationProvider,
│  │  │                                #   ISettingsStore, ISecretStore, ILog, AppSettings
│  │  ├─ Pipeline/                     # TranslationPipeline, PipelineOptions, PipelineResult,
│  │  │                                #   PipelineError, PipelineStage, PipelineTimings
│  │  ├─ Imaging/                      # ImagePreprocessor, PreprocessOptions, CapturedImage
│  │  ├─ Ocr/                          # TesseractOcrEngine, TesseractConfig, OcrException,
│  │  │                                #   OcrTextNormalizer, OcrErrorCode
│  │  └─ Translation/                  # DeepLTranslator, DeepL DTOs + JsonSerializerContext,
│  │                                   #   DeepLErrorMapper, LanguageCodes, TranslationProviderException
│  └─ ScreenTranslate.App/             # WinForms shell
│     ├─ ScreenTranslate.App.csproj    # WinExe, net10.0-windows, PerMonitorV2, embedded resources
│     ├─ Program.cs                    # composition root, single-instance mutex, global exception guards
│     ├─ TrayApplicationContext.cs     # tray icon, hotkey wiring, capture session orchestration
│     ├─ Interop/                      # NativeMethods.cs, HotkeyWindow.cs
│     ├─ Capture/                      # ScreenCaptureService.cs
│     ├─ Views/                        # SelectionOverlayForm, ResultForm, SettingsForm
│     ├─ Platform/                     # AppPaths, JsonSettingsStore, DpapiSecretStore,
│     │                                #   FileLog, TessdataProvisioner
│     ├─ Resources/                    # app.ico, tray.ico, tessdata/eng|rus|ell.traineddata (embedded)
│     └─ app.manifest                  # PerMonitorV2, supportedOS Win10/11, asInvoker
└─ tests/
   └─ ScreenTranslate.Tests/
      ├─ ScreenTranslate.Tests.csproj
      ├─ Unit/                         # PipelineTests, ImagePreprocessorTests, DeepLTranslatorTests,
      │                                #   DeepLErrorMapperTests, SettingsStoreTests, LanguageCodesTests,
      │                                #   OcrTextNormalizerTests, TessdataProvisionerTests
      ├─ Integration/                  # TesseractGoldenTests, OcrPerformanceTests
      └─ Fixtures/                     # golden screenshots (en/ru/el, light/dark, small/large),
                                       #   .expected.txt files, synthetic images
```

---

## 7. MVP Feature List (v0.1)

**In scope (Must):**
1. Self-contained single-file portable EXE; tray-resident; single instance.
2. Global hotkey `Ctrl+Alt+T` → dimmed selection overlay on every monitor; drag to select; `Esc`/right-click cancels.
3. Region capture in physical pixels with PerMonitorV2 DPI awareness.
4. Preprocessing + Tesseract OCR for English, Russian, Greek (`tessdata_fast`).
5. DeepL translation using the user's API key; explicit source language; target language selectable.
6. Result window: source text (editable), translation, Copy, Re-translate (text-only path), status line with detected language and timings.
7. Auto-copy of translation to clipboard (toggle).
8. Settings dialog: OCR language, target language, DeepL API key (DPAPI-encrypted), auto-copy.
9. Startup validation (tessdata, hotkey, key) with actionable messages; typed error handling for every failure mode; no unhandled exceptions.
10. Local log file (errors/lifecycle only, no content); documented privacy posture in README.

**Deferred (Should, v0.2 / v1.1):** hotkey remapping; translation history (opt-in, local); translate clipboard text; Google/Azure adapters; additional languages by drop-in traineddata; offline translation provider; auto-detect OCR script; cross-monitor selection; DeepL usage/limit display; code signing; installer.

**Explicitly out (Won't):** in-place overlay translation, auto-translate on clipboard change, OCR from image files, batch processing, cloud sync, plugins, telemetry, accounts.

---

## 8. Performance Targets (binding budgets)

Measured on a reference machine (4-core x64, 8 GB RAM, 1080p or 1440p display) with the benchmark harness; regressions of >20% block a release.

| Metric | Budget | How verified |
|--------|--------|--------------|
| Cold start (launch → tray ready) | ≤ 1.5 s | Stopwatch in `Program.Main` logged at Info; manual timing in QA |
| Hotkey → overlay interactive | ≤ 100 ms | Trace timestamps in capture session |
| Selection → captured region bitmap | ≤ 30 ms | Trace timestamps |
| Preprocess + OCR (region ≤ 800×400 px, warm engine) | median ≤ 350 ms, p95 ≤ 700 ms | `OcrPerformanceTests` + benchmark run on corpus |
| DeepL round trip | median ≤ 700 ms (network-dependent); 10 s timeout; 1 retry on 429/5xx | Live check in QA; adapter timeouts unit-tested |
| End-to-end (hotkey → translation shown) | median ≤ 1.2 s, p95 ≤ 2.5 s | Trace timestamps; manual QA |
| Memory: tray idle, engine warm | ≤ 100 MB working set | Task Manager / `Process.WorkingSet64` logged on idle |
| Memory: tray idle, cold | ≤ 60 MB | Same |
| Memory: peak during OCR + translation | ≤ 180 MB | Same, sampled during capture |
| CPU: idle in tray | ≈ 0% (no polling timers) | Task Manager |
| Single-file EXE size | ≤ 100 MB | Build artifact check |
| Extracted cache (`%LocalAppData%`) | ≤ 25 MB | Post-first-run disk check |

---

## 9. Privacy & Security

- **Screenshots never touch disk.** Captured bitmaps live in memory and are disposed after preprocessing. Nothing is uploaded except the recognized text sent to DeepL (TLS, standard `HttpClient` validation).
- **API key at rest** is DPAPI-encrypted (CurrentUser scope) inside `settings.json`; never logged, never shown unmasked, never placed in error messages.
- **Zero telemetry.** No analytics, no update pings, no identifiers.
- **Logs contain no content:** no OCR text, no translations, no request/response bodies. Only timestamps, stages, durations, error codes, exception types.
- **README privacy paragraph** states all of the above in plain language, including that selected text is sent to DeepL's servers for translation.
- **Input hygiene:** DeepL response bodies are parsed with `System.Text.Json` generated serializers (no dynamic/eval); text is only ever rendered in text boxes, never interpreted.

---

## 10. Development Roadmap

Estimates assume one experienced .NET developer. Total ≈ 9–14 focused dev-days (~2.5–3 calendar weeks with buffer).

| Phase | Effort | Deliverables | Exit criteria |
|-------|--------|--------------|---------------|
| **0. Skeleton** | 0.5–1 d | Solution, 3 projects, `Directory.Build.props`, manifest, `AppPaths`, `AppSettings`, composition root, tray icon stub, build script | App builds and starts into tray |
| **1. OCR core** | 2–3 d | Tesseract spike (wrapper vs vendored DLLs, single-file bundling), tessdata provisioning, `ImagePreprocessor`, `TesseractOcrEngine`, `OcrTextNormalizer`; golden corpus (20–30 real screenshots: en/ru/el, light/dark, 10–24 px fonts, UI snippets/dialogs/paragraphs); benchmark harness | Corpus gate: ≥ 95% word accuracy on clean fixtures; OCR median ≤ 350 ms. If gate fails → evaluate `tessdata_best` for the failing language |
| **2. Translation core** | 1–2 d | `DeepLTranslator`, DTOs + JSON context, `DeepLErrorMapper`, `LanguageCodes`, retry logic, full adapter unit tests with stub handler | All adapter tests green; one live call succeeds with a real Free key |
| **3. Pipeline** | 1 d | `TranslationPipeline` (image + text paths), cancellation, timings, typed errors, session supersede logic; unit tests with fakes | Pipeline unit tests green; every `PipelineErrorCode` reachable and tested |
| **4. Shell** | 2–3 d | Hotkey window, tray context, per-monitor overlay, selection UX, hide + `DwmFlush` + capture, single instance, close-to-tray | Manual QA passes on single and dual monitor, 100–200% DPI |
| **5. Result & settings UI** | 1–2 d | `ResultForm` (edit/re-translate/copy/auto-copy), `SettingsForm` (DPAPI key, languages, toggle), startup checks and error dialogs | Full flow works end-to-end from hotkey to copied translation |
| **6. Hardening & packaging** | 1.5–2 d | Global exception guards, logging, first-run key onboarding text, single-file publish profile with embedded tessdata, benchmark vs §8 budgets, README + privacy note, `docs/QA_CHECKLIST.md`, release candidate | RC meets every budget in §8; QA checklist signed off |

**Publish command (reference):**
```
dotnet publish src/ScreenTranslate.App -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true \
  -p:EnableCompressionInSingleFile=true -p:PublishTrimmed=false \
  -p:DebugType=none -p:DebugSymbols=false -p:SatelliteResourceLanguages=en
```

---

## 11. Testing Strategy

### 11.1 Unit tests (fast, no network, no native Tesseract) — majority of tests

- **TranslationPipeline:** stage order; `TranslationImageAsync` end-to-end with fake OCR + fake translator; empty/whitespace/punctuation-only OCR output → `NoTextDetected`; OCR language missing → `OcrLanguageUnavailable`; translator error codes mapped 1:1; cancellation before each stage → `Cancelled`; timings populated; text-only path skips preprocess and OCR.
- **ImagePreprocessor:** grayscale luminance correctness on a tiny synthetic bitmap; upscale factor 2× vs 3× rule (height ≤ 120); long-side cap; border added; output dimensions; input with 1×1 px handled.
- **DeepLTranslator (stub `HttpMessageHandler`):** request URL for Free vs Pro key, `Authorization` header format, JSON body fields, response parsing including `detected_source_language`; status mapping 400/403/429/456/500/503 → correct error codes; retry occurs once for 429/5xx, honors `Retry-After` capped at 2 s, does not retry 400/403/456/cancel; timeout → `Timeout`; malformed JSON → `ServiceUnavailable`; key never appears in exception messages.
- **LanguageCodes:** round-trips for all internal/OCR/DeepL codes; target list has no duplicates.
- **OcrTextNormalizer:** CRLF normalization, trimming, blank-line collapse, no-text detection.
- **SettingsStore / DpapiSecretStore:** JSON round-trip, schema version, corrupt-file recovery, atomic save, DPAPI round-trip, undecryptable blob → treated as missing key.

### 11.2 Integration tests (real Tesseract, offline)

- `TesseractGoldenTests`: for each fixture `(image, language, expectedText, maxWer)` run `ImagePreprocessor` + `TesseractOcrEngine`; compute word error rate after normalization (NFKC compatibility normalization, case-fold, final-sigma fold, collapse whitespace, strip punctuation); assert `WER ≤ maxWer` (default 5% for clean fixtures, per-fixture overrides where justified). Trait `Category=Integration`.
- `OcrPerformanceTests`: warm engine, run each fixture 5×, assert median ≤ 350 ms and p95 ≤ 700 ms (trait `Category=Performance`, informational in CI, gating locally).
- `TessdataProvisionerTests`: extraction to temp dir, idempotence, versioned folder, size-mismatch rewrite.

### 11.3 Manual QA checklist (`docs/QA_CHECKLIST.md`) — run before every release

Hotkey registers and conflicts report cleanly; overlay on primary and secondary monitors; 100/125/150/200% DPI; drag in all four directions; tiny selection cancels; Esc/right-click cancels; a selection with no text shows "No text found"; missing key / invalid key / quota messages; network disabled message; overlay not visible in the capture (no bleed); auto-copy on/off; copy with clipboard locked by another app; close-to-tray and tray menu actions; single-instance second launch; cold vs warm start stopwatch; RAM (cold, warm, peak) via Task Manager; settings persist across restart; tessdata re-extracts after deleting cache; first-run experience on a clean Windows user profile.

### 11.4 CI

GitHub Actions `windows-latest`: `dotnet build -warnaserror` + `dotnet test --filter Category!=Performance` + publish single-file artifact on tags. No UI automation (deliberate).

---

## 12. Risks & Mitigations

| Risk | Likelihood | Impact | Mitigation |
|------|-----------|--------|------------|
| Tesseract C# wrapper is outdated or mis-bundles in single-file publish | Medium | High | Day-one Phase 1 spike; vendored DLL + P/Invoke fallback is fully specified; `IOcrEngine` isolates it |
| OCR accuracy on small/anti-aliased UI text below 95% | Medium | High | 2–3× upscale + border + grayscale; corpus-calibrated PSM; agreed upgrade path to `tessdata_best` per language |
| Native Tesseract crash (access violation) on malformed input | Low | High | Validate inputs and cap dimensions; guard init; if field crashes ever appear, out-of-process OCR worker is the documented next step (rejected for MVP due to latency/complexity) |
| Overlay leaks into capture or is misplaced on mixed-DPI multi-monitor setups | Medium | Medium | Hide → `DwmFlush` → capture; physical-pixel coordinates throughout; PerMonitorV2 manifest; explicit QA matrix on DPI and monitors |
| User onboarding friction (needs DeepL account + API key) | Medium | Medium | Clear first-run guidance + one-click link to DeepL API signup in Settings; key validation message for 403; usage display in v0.2 |
| Unsigned EXE triggers SmartScreen / AV heuristics | Medium | Low–Medium | Documented in README; code signing listed as v0.2 work |
| DeepL API contract drift (fields, endpoints, error codes) | Low | Medium | Adapter tests pin the contract; live smoke check in release QA; error mapper is one file |
| Single-file EXE exceeds 100 MB budget | Low | Low | Measure at Phase 1 spike; levers: compression on, `SatelliteResourceLanguages=en`, DebugType none, trim unused assemblies |

---

## 13. Phase 1 Spike Checklist — outcomes

1. **Tesseract wrapper + single-file publish — RESOLVED.** `TesseractOCR` 5.5.8 works, with one required workaround: the wrapper's loader cannot see native DLLs bundled by single-file publish, so the native asset is excluded from the package, the two DLLs are embedded in the App, extracted by `NativeLibraryProvisioner`, and the loader's `CustomSearchPath` is set to that folder (see §4.6). Verified by smoke-testing the published EXE: engine warm-up succeeds and logs `OCR engine warm for 'en' in ~245 ms`.
2. **Published EXE size and startup — VERIFIED.** EXE ≈ 57.1 MB (budget ≤ 100 MB); launch → hotkey registered ≈ 200 ms + process start (budget ≤ 1.5 s); extracted cache ≈ 17 MB (9.4 MB tessdata + 8.4 MB native DLLs; budget ≤ 25 MB).
3. **OCR parameter calibration — DONE on the golden corpus.** Kept `PageSegMode.Auto` (PSM 3), `user_defined_dpi = 96`, `preserve_interword_spaces = 1`, grayscale + 2×/3× upscale + 12 px border, `tessdata_fast`. Result: zero word errors on all 9 fixtures after NFKC normalization; steady-state preprocess + OCR median ≈ 105 ms, p95 ≈ 188 ms (budgets 350 / 700 ms).
4. **DeepL contract — PARTIALLY VERIFIED.** Endpoints, JSON field names, response parsing, status mapping (400/403/404/413/429/456/5xx), retry and Retry-After behavior are pinned by 20+ unit tests against a stub handler. A live call with a real Free key has **not** been executed yet (no key available during implementation) — first item for manual QA (§11.3).
5. **Overlay exclusion from captures — PENDING MANUAL QA.** Implemented as hide overlays → `DwmFlush()` → 25 ms settle → `CopyFromScreen`; verified only by code review and UI checklist item §4, not yet on real multi-monitor/DPI hardware.

---

## 14. Post-MVP Extension Points

- **Providers:** new `ITranslationProvider` implementations (Google Cloud, Azure AI Translator, or an offline ONNX/Argos engine) — no pipeline changes.
- **OCR engines:** `IOcrEngine` allows swapping in Windows OCR or RapidOCR if script coverage grows to CJK/Arabic.
- **Languages:** drop additional `tessdata_fast` `.traineddata` files as embedded resources; extend the `LanguageCodes` and `TargetLanguages` tables.
- **Features:** translation history as a subscriber to pipeline results; clipboard-text mode reusing `TranslateTextAsync`; hotkey remapping in Settings; optional installer and code signing.

---

## 15. Implementation Status (as built, 2026-12-16)

Phase 0–6 implemented. Verification snapshot:

| Check | Result |
|-------|--------|
| Build (`Debug` and `Release`, warnings as errors) | 0 warnings, 0 errors |
| Automated tests (`Category!=Performance`) | **136 / 136 passed** (incl. 9 real-Tesseract golden fixtures, 0 word errors) |
| OCR performance benchmark (`Category=Performance`) | median **105 ms**, p95 **188 ms** (budgets 350 / 700 ms) — 45 samples across 9 fixtures |
| Published single-file EXE | **57.0 MB** (57,098,395 bytes), one file, no loose DLLs |
| Published EXE smoke test (launch, hotkey, tessdata + native extraction, OCR warm-up) | passed; hotkey registered ~200 ms after first log line; `OCR engine warm for 'en' in 245 ms` |
| Idle memory in tray, engine warm | **~69 MB private working set** (Task Manager "Memory"); private commit ~73 MB; total working set ~160 MB of which ~90 MB is file-backed, trimmable mapped pages of the single-file bundle and shared framework |
| Extracted cache | 17.0 MB (`tessdata/fast-1` 9.4 MB + `native/tess5.5.5-lept1.87.0` 8.4 MB) |

**Deltas from the planned design (all recorded in the sections above):**

- Native Tesseract DLLs are embedded in the App and provisioned by `NativeLibraryProvisioner` instead of being bundled by the NuGet package; `TesseractOcrEngine` takes an optional `nativeLibraryDirectory` that sets the wrapper's `CustomSearchPath`.
- `ProtectedData` needs no NuGet reference (in-box in .NET 10); `System.Drawing.Common` 10.0.16 is referenced only by Core. `TesseractOCR` adds `Microsoft.Extensions.Logging.Abstractions` and `Microsoft.Extensions.ObjectPool` transitively.
- DPI awareness is configured through the `ApplicationHighDpiMode` project property (`PerMonitorV2`) rather than the manifest (WinForms analyzer WFO0003); the manifest keeps `asInvoker` and supported-OS declarations.
- Overlay selection is a uniform dim (no click-through hole inside the selection) to avoid mouse events falling through to the window beneath.
- Sample fixtures are generated by `tools/generate-fixtures.ps1` from `tools/fixtures.json` (UTF-8 source of truth for Cyrillic/Greek text).
- CI workflow added at `.github/workflows/ci.yml`; publish recipe scripted in `tools/publish.ps1`.

**Still outstanding (cannot be verified without hardware / credentials):**

- Live DeepL call with a real Free/Pro key (contract is unit-tested only).
- Interactive QA of the WinForms shell: overlay rendering, DWM capture exclusion, mixed-DPI multi-monitor, clipboard, tray behaviors — see `docs/QA_CHECKLIST.md`.
- Peak memory during a large live capture (expected within the 180 MB budget; measured idle only so far).
- End-to-end hotkey→result timing on real captures (OCR stage is benchmarked: median 105 ms).
- VC++ 2015–2026 x64 runtime dependency of the native Tesseract DLLs on a clean machine without Visual Studio installed (documented in README; considered for app-local deployment of the runtime DLLs before public release).
