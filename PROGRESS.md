# PeteMeet / QuietLog — Progress Log

**Last updated:** 2026-12-03

**Workspace:** `c:\Users\preetamshenoy\Programming\SpyLog`  
**Repository:** https://github.com/preethamshenoy-ai/PeteMeet  
**Pull Request:** https://github.com/preethamshenoy-ai/PeteMeet/pull/1 (`feat/quietlog-v1.1` → `main`)

## Latest status | 2026-11-29

The Store-readiness changes are in PR #1 for review. Local verification produced unsigned x64 and ARM64 Release MSIX packages. The Microsoft Store release is pending Partner Center configuration and signed-package validation.

Follow-up certification fixes are now prepared locally: the UI no longer claims "100% Offline" before the first model download, consent and recovery messages are localized across all six supported languages, and the footer no longer advertises v1.1 while the first Store package is version 1.0.0.0. These follow-up changes are not yet committed or pushed.

- Retargeted the app, core library and tests to .NET 10. Updated Windows App SDK and SQLite, bundled the .NET runtime for both architectures, and fixed capability ordering in the MSIX manifest.
- Added a consent confirmation before capture and moved speech model preparation ahead of recording. Disabled screen-share hiding by default, removed the conflicting global shortcuts, and blocked window closure during active capture or transcription.
- Switched to streaming 16 kHz mono WAV files. QuietLog attempts to transcribe a partial meeting after a capture interruption, offers an in-app retry after transcription failure, and attempts to remove temporary audio after saving the transcript.
- Removed the 50-meeting vault limit and made the transcript preview read-only.
- Made the durable Pro add-on ID configurable with `QuietLogProStoreId`. The purchase button is hidden until the ID is configured, and the Microsoft Store purchase dialog displays the price. The [README](README.md) includes build instructions and a privacy disclosure draft.

### Verification

- Automated tests on .NET 10 passed 40 of 40, including 10 cases for the audio writer.
- Unsigned x64 and ARM64 Release MSIX packages built successfully. Both packaging runs warned that `mspdbcmf.exe` was unavailable, so they did not generate symbol packages.
- Signed installation, live microphone and system audio capture, offline transcription, Store purchases, license restoration, and Windows App Certification Kit results are still unverified.

### Remaining work

The full submission steps, including the Partner Center values to record and a handoff prompt for another assistant, are in [STORE-UPLOAD-PROCEDURE.md](STORE-UPLOAD-PROCEDURE.md). The manifest identity is still a placeholder (`CN=PreetamShenoy`) and must be replaced with the Partner Center values before any package can be uploaded. Store packages are built as plain unsigned `.msix` files, because `UapAppxPackageBuildMode=StoreUpload` fails with the `dotnet` command.

- [ ] Review and merge PR #1.
- [ ] Associate the app with Partner Center, configure the durable add-on with the real Store ID, and publish the completed privacy policy URL.
- [ ] Build the Store submission bundle and verify signed installations on clean x64 and ARM64 PCs. Test initial model download, offline transcription, audio-device interruption, the free-tier limit, Pro purchase and restoration, and run the Windows App Certification Kit.
- [ ] Complete Partner Center submission after validation.

Known gaps include recording recovery after app restart and automatic audio-device switching.

## Previous status | 2026-11-28

---

## 1. Embedded Codebase
Extracted and embedded `QuietLog-v1.1-Verified.zip` into the workspace:
- `QuietLog.sln`
- `QuietLog.Core/` (`Models/TranscriptSegment.cs`, `Policies/FreeTierPolicy.cs`, `Services/ExportService.cs`, `Services/VaultDatabaseService.cs`, `Utilities/FilenameSanitizer.cs`, `Utilities/FtsQuerySanitizer.cs`)
- `QuietLog/` (WinUI 3 app: `App.xaml`/`.cs`, `MainWindow.xaml`/`.cs`, `Package.appxmanifest`, `app.manifest`, `Assets/`, `Interop/`, `Services/`)
- `QuietLog.Tests/` (`CoreFeatureTests.cs`)
- `README.md` & `QuietLog-PRD-and-Progress.md`

---

## 2. Code Review & Fixes Applied

### Compilation Fixes
- **`QuietLog.Core/Utilities/FtsQuerySanitizer.cs`**: Restored escaped quotes (`$"\"{token}\"*"`) in `BuildSafeMatchQuery`.
- **`QuietLog.Core/Services/ExportService.cs`**: Restored escaped quotes inside OpenXML string literals in `WriteDocx` and `DocxParagraph`.
- **`QuietLog.Tests/CoreFeatureTests.cs`**: Restored escaped quotes in FTS5 test inputs/expectations.
- **`QuietLog/MainWindow.xaml.cs`**: Fixed `TimeSpan` format escapes (`{elapsed:mm\\:ss}`) in `Timer_Tick` and `AddLivePin`.
- **`QuietLog/Services/AudioCaptureService.cs`**: Added missing `using NAudio.CoreAudioApi;` required for `WasapiCapture`.
- **`QuietLog/Services/WhisperTranscriptionService.cs`**: Updated `WhisperGgmlDownloader.Default.GetGgmlModelAsync(...)` to the `Whisper.net` 1.7.4 static method `WhisperGgmlDownloader.GetGgmlModelAsync(...)`.

### Runtime, Threading & Test Fixes
- **`QuietLog/Services/StoreLicenseService.cs`**: Replaced eager field initialization of `StoreContext.GetDefault()` with lazy initialization inside `GetStoreContext()` so unpackaged debug runs are handled cleanly by `IsProUnlockedAsync()`'s `try/catch`.
- **`QuietLog/MainWindow.xaml.cs`**:
  - Separated `_recordingTitle` from `_activeTitle` so browsing historical Vault meetings during a live recording does not overwrite the active recording's title.
  - Offloaded `_audio.StopAndResample(...)` to `Task.Run` to avoid blocking the WinUI 3 UI thread during resampling.
  - Added `TryCopyToClipboard` to handle clipboard lock errors gracefully.
- **`QuietLog/Services/AudioCaptureService.cs`**: Added `try/catch` around `_silenceClock` (`WasapiOut`) initialization and full resource cleanup if `StartSession` throws.
- **`QuietLog/Services/WhisperTranscriptionService.cs`**: Switched `File.OpenWrite(tempPath)` to `File.Create(tempPath)` so retried model downloads truncate stale partial files.
- **`QuietLog.Core/Services/VaultDatabaseService.cs`**: Parsed `CreatedUtc` with `CultureInfo.InvariantCulture` and `DateTimeStyles.RoundtripKind` in `ListRecentMeetings`.
- **`QuietLog.Tests/CoreFeatureTests.cs` & `QuietLog.Tests.csproj`**:
  - Updated `.docx` XML assertion to verify both XML-escaped output (`docXml.ToString()`) and decoded text (`docXml.Root!.Value`).
  - Added `SqliteConnection.ClearAllPools()` in `finally` before deleting temporary `.db` test files on Windows.
  - Added `<RollForward>Major</RollForward>` so `net8.0` tests execute on machines with newer .NET runtimes (verified on .NET `10.0.3`).

---

## 3. Build & Test Verification
- **`dotnet build QuietLog\QuietLog.csproj -p:Platform=x64 --no-restore`**: Succeeded (`0 Warning(s)`, `0 Error(s)`).
- **`dotnet test QuietLog.Tests\QuietLog.Tests.csproj --no-restore`**: **30/30 passed** (`0 failed`, `0 skipped` — 12 core feature tests + 18 localization & i18n tests).

---

## 4. Full Localization & i18n Testing
- **Languages Supported:** `en-US` (default), `hi` (Hindi / Devanagari), `es` (Spanish), `fr` (French), `de` (German), and `ja` (Japanese), using neutral BCP-47 fallback so regional variants (`hi-IN`, `es-MX`, `fr-CA`, `de-AT`, `ja-JP`) resolve automatically.
- **`QuietLog.Core` Resources:** Added `QuietLog.Core/Resources/AppStrings.cs` + `AppStrings.resx` and satellite `.resx` files (`hi`, `es`, `fr`, `de`, `ja`), and localized `ExportService` (Markdown/DOCX headers, AI prompt, invariant SRT timestamps), `VaultDatabaseService` (`UntitledMeeting`, culture-aware `"g"` date formatting), `MainWindow.xaml.cs` (window title, recording/status/error/consent/Pro messages, file picker labels), and `WhisperTranscriptionService.cs` (model download progress).
- **WinUI 3 XAML & Manifest:** Added `<DefaultLanguage>en-US</DefaultLanguage>` in `QuietLog.csproj`, `x:Uid` bindings across all UI elements in `MainWindow.xaml` (plus `ScrollViewer` / `MinWidth` to avoid text clipping in longer languages), and `QuietLog/Strings/<locale>/Resources.resw` across all 6 languages.
- **Unicode i18n Bug Fixed:** Updated `FtsQuerySanitizer` regex from `[\p{L}\p{N}_]+` to `[\p{L}\p{M}\p{N}_]+` so Unicode combining marks (Devanagari vowel signs, Arabic diacritics, NFD-decomposed accents) remain intact inside FTS5 tokens.
- **i18n Test Coverage (`QuietLog.Tests/LocalizationAndI18nTests.cs`):** Verified `.resx` key parity & `{0}`/`{1}` placeholder consistency across all 6 locales, regional & fallback resolution, WinUI `.resw` key parity against every `x:Uid` in `MainWindow.xaml`, Unicode combining-mark FTS5 sanitization, multilingual SQLite FTS5 & culture date formatting, localized Markdown/DOCX/invariant SRT export across all 6 cultures, and multilingual `FilenameSanitizer`.

---

## 5. Git & Pull Request Setup
- Added `.gitignore` for `.NET`, Visual Studio, WinUI/MSIX packaging, and SQLite/test artifacts.
- Configured `origin` → `https://github.com/preethamshenoy-ai/PeteMeet.git`.
- Pushed `main` (`4af1953`: `chore: initialize repository with .NET .gitignore`).
- Pushed `feat/quietlog-v1.1` (`15d992d`: `feat: embed QuietLog v1.1 solution with review fixes`).
- Opened Pull Request #1: https://github.com/preethamshenoy-ai/PeteMeet/pull/1
