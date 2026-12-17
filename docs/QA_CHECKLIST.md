# ScreenTranslate — Manual QA Checklist (v0.1)

Run through this list on a Release build before every release. Record the build/commit and machine (display configuration, DPI scaling, Windows build) at the top. Automated tests cover the pipeline, DeepL adapter, settings/DPAPI and OCR corpus; this checklist covers the WinForms shell, OS integration and the live network path.

**Build under test:** ____________________  **Date:** ____________  **Machine / displays / DPI:** ____________________

## 1. First run and startup

- [ ] Delete `%AppData%\ScreenTranslate` and `%LocalAppData%\ScreenTranslate`. Launch `ScreenTranslate.exe` (single file, extracted from the published artifact).
- [ ] Tray icon appears; hotkey confirmation is logged (`Registered global hotkey Ctrl+Alt+T`); no error dialogs.
- [ ] Log shows `OCR engine warm for 'en' in … ms` within ~2 s (cold start → tray ready ≤ 1.5 s stopwatch).
- [ ] Cache is recreated: `%LocalAppData%\ScreenTranslate\tessdata\fast-1\{eng,rus,ell}.traineddata` and `…\native\tess5.5.5-lept1.87.0\{tesseract55.dll,leptonica-1.87.0.dll}`.
- [ ] Launching a second instance shows "already running in the system tray" and exits; first instance unaffected.
- [ ] Log file exists in `%LocalAppData%\ScreenTranslate\logs\app.log` and contains no recognized text or API key.

## 2. Settings and API key

- [ ] Tray → Settings… opens the dialog; source language (English / Russian / Greek), target language, API key (masked) and auto-copy controls are present.
- [ ] "Get a free DeepL API key" opens the DeepL page in the browser.
- [ ] Saving an invalid key is possible; the error only appears when translating (`InvalidApiKey` message: "DeepL rejected the API key. Check it in Settings.").
- [ ] `%AppData%\ScreenTranslate\settings.json` exists, is readable JSON, and contains `protectedApiKey` that is **not** the plaintext key.
- [ ] Restart the app: settings and key persist and masking still works.
- [ ] Corrupt test: replace `settings.json` with `{broken`, restart. App starts with defaults, logs a warning, and creates `settings.corrupt.json`.

## 3. Hotkey and selection overlay

- [ ] Press `Ctrl+Alt+T`: every monitor dims within ~100 ms (overlay feels instant).
- [ ] Crosshair cursor; dragging shows the selection rectangle, light fill and live `W × H` readout.
- [ ] Drag in all four directions (top-left→bottom-right, bottom-right→top-left, etc.) — the resulting region matches the drawn rectangle.
- [ ] Single monitor: drag from the primary display; on multi-monitor: repeat with the overlay on each monitor (selection is confined to one monitor — expected).
- [ ] `Esc` cancels the overlay on each monitor; right-click cancels; a click without drag cancels; tiny drag (< 8×8 px) cancels.
- [ ] Pressing the hotkey while the overlay is open does nothing disruptive.
- [ ] Test at 100%, 125%, 150% and 200% display scaling (and mixed-DPI dual monitors if available): the captured region is pixel-accurate (text at the selection edges is not shifted/cropped wrongly).
- [ ] Registered-hotkey conflict: run another app that owns `Ctrl+Alt+T`, start ScreenTranslate → clear warning balloon appears; tray menu "Translate now" still works.

## 4. OCR → translation flow

- [ ] Select a region with an English sentence on a light theme (e.g., this checklist in a browser): OCR completes, translation appears, status line shows `DeepL · detected EN · OCR … ms · translated … ms`.
- [ ] **Overlay does not leak into the capture** (no dim/border pixels in the recognized text) — test on a light background.
- [ ] Dark-theme source text works.
- [ ] Switch OCR source language to Russian in Settings; translate a Russian sentence; then Greek. All succeed (first use of each language pays a one-time engine warm-up).
- [ ] Select a region with no text (blank area or image): status shows "No text was found in the selected region."; previous text boxes are not misleadingly overwritten with stale content.
- [ ] Select a very large region (e.g., full screen, 4K if available): completes, no crash, memory returns after completion.
- [ ] Press `Ctrl+Alt+T` again while a translation is in flight: the in-flight run is superseded/cancelled; the new selection's result wins; no stale result overwrites it.
- [ ] Press `Esc` while the result window is busy: status shows "Translation was cancelled."

## 5. Result window and clipboard

- [ ] Source text box is editable; edit the text and click **Re-translate** → translation updates for the edited text (no OCR re-run; OCR time not shown).
- [ ] Re-translate with empty/whitespace source → "There is no text to translate."
- [ ] **Copy translation** copies the translated text; paste elsewhere to confirm.
- [ ] Auto-copy ON: a successful translation is on the clipboard immediately (paste into Notepad); status mentions "copied to clipboard".
- [ ] Auto-copy OFF: clipboard is untouched by a new translation.
- [ ] Copy while another app holds the clipboard open (e.g., a clipboard-history tool or a quick burst of copies): app retries and either succeeds or shows "The clipboard is busy. Try Copy again." — no crash.
- [ ] Closing the result window hides it to the tray; double-clicking the tray icon or "Show result window" brings it back with content intact.

## 6. Error handling and live network path

- [ ] No API key configured: status shows "Add your DeepL API key in Settings." (source text from OCR is still shown).
- [ ] Invalid API key: status shows "DeepL rejected the API key. Check it in Settings."
- [ ] Disable networking (airplane mode / disable adapter) and translate: status shows "Could not reach DeepL. Check your internet connection." after a brief retry; app stays responsive.
- [ ] Restore networking: next translation succeeds without restarting.
- [ ] If a Free key is near its quota, check the 456 message ("The DeepL character quota for this billing period is used up.") — optional/simulated if no key available.
- [ ] Log contains error codes (`Pipeline ended: MissingApiKey` etc.) and exception types only — no recognized text, no translations, no API key.

## 7. Resource budgets (Task Manager / Get-Process)

Reference: 4-core x64, 8 GB RAM, idle in tray with engine warm.

- [ ] Idle memory (Task Manager "Memory" column / private working set): **≤ 100 MB** (measured in build: ~69 MB warm).
- [ ] Cold idle (before engine warm-up, if observable): ≤ 60 MB.
- [ ] Peak during a large selection OCR + translation: **≤ 180 MB** private working set; returns to idle levels afterwards.
- [ ] Idle CPU ≈ 0% (no timers/polling).
- [ ] Published `ScreenTranslate.exe` size ≤ 100 MB (measured: ~54.5 MiB / 57.1 MB).
- [ ] Extracted cache ≤ 25 MB (measured: ~17 MB).

## 8. Exit and tray

- [ ] Tray → Exit: process ends, tray icon disappears, `ScreenTranslate exiting.` is logged, hotkey is released (other apps can register `Ctrl+Alt+T`; relaunching ScreenTranslate works).
- [ ] Exiting while a translation is in flight: no error dialogs, process exits.
- [ ] Tray → Translate now starts the overlay without the hotkey (sanity check that tray menu wiring is intact).

## 9. Distribution smoke test (per release artifact)

- [ ] Copy only `ScreenTranslate.exe` to a clean folder on a machine/user profile without the .NET 10 SDK and run it (confirms self-contained single file).
- [ ] Confirm no loose DLLs are needed next to the EXE.
- [ ] Note SmartScreen behavior for the unsigned binary (expected warning) and record it in the release notes.
- [ ] On a machine without the VC++ 2015–2026 x64 runtime: confirm the error path produces a clear OCR-initialization message (not a crash); install the runtime and verify recovery.
