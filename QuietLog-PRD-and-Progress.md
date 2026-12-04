# QuietLog — Detailed Product Requirements Document (PRD) & Work Completed Log

**Product Name:** QuietLog — Offline Meeting Notes & Transcriber  
**Publisher / Brand:** Preetam Shenoy (Microsoft Store Individual Developer Account)  
**Platform:** Native Windows 10 (19041+) & Windows 11 (x64 & ARM64, MSIX packaged)  
**Monetization:** Free download (unlimited recordings up to 20 minutes) + **USD $2.99 One-Time Pro Unlock** (Microsoft Store Durable Add-On)  
**Document Date:** November 28, 2026

---

## 1. Executive Summary & Market Rationale

QuietLog is a lightweight (~30 MB), 100% offline native Windows 11 desktop utility that captures microphone ("Me") and system audio ("Remote") simultaneously with zero meeting bot, transcribes locally on the user's PC using quantized Whisper models, and stores searchable timestamped notes in a local SQLite vault.

### Why This Product Wins in Late 2026
- **Massive Addressable Market:** Windows reached [1.6 billion monthly active devices and 1 billion Windows 11 users in 2026](https://www.zinstall.com/research/windows-11-adoption-statistics).
- **Extreme 50×–100× Price Anchor:** Cloud meeting notetakers charge **$14–$39/month** ([Granola $14–$35/mo](https://www.notetimeapp.com/blog/best-meeting-notes-app), [Notion AI $20/mo](https://superframeworks.com/articles/best-granola-alternatives), [Jamie €39/mo](https://superframeworks.com/articles/best-granola-alternatives), [Voibe $349 lifetime](https://superframeworks.com/articles/best-granola-alternatives)). Undercutting $168–$468/year with a **$2.99 one-time** native app creates a viral impulse-buy hook.
- **2026 Cloud Privacy Backlash:** Major cloud notetakers face active privacy and wiretap litigation (*Chamberlain v. Granola*, *In re Otter.AI Privacy Litigation*, *Cruz v. Fireflies.AI* — [Superframeworks, Sep 2026](https://superframeworks.com/articles/best-granola-alternatives)), driving urgent demand for zero-cloud, zero-bot tools.
- **Weak Local Windows Store Competition:** The primary offline Microsoft Store rival ([TrueMinutes](https://apps.microsoft.com/detail/9p4ngf448kx4)) is built on Electron and requires ~7 GB of disk space. QuietLog ships as a ~30 MB native WinUI 3 MSIX and downloads speech models on-demand.
- **Zero Marginal Operating Cost:** All audio capture, Whisper transcription, SQLite indexing, and `.docx`/`.md`/`.srt` exports run 100% on the user's PC—zero backend servers, zero API token bills.

---

## 2. Monetization & Month-1 $10,000 Unit Economics

Under Microsoft Store's [85/15 app revenue share](https://www.gamesindustry.biz/microsoft-store-gives-app-developers-option-to-keep-100-of-revenue-but-not-games), Microsoft acts as Merchant of Record across 200+ markets (handling VAT/sales tax automatically) and pays out **$2.54 net per $2.99 US sale** (~$2.25 blended globally with regional pricing).

| Month-1 Target Scenario | Price / Net Unit | Paid Units Needed | Free Installs Needed (8% Conv.) | Daily Paid Pace |
| --- | ---: | ---: | ---: | ---: |
| $10,000 Gross Sales | $2.99 / $2.99 | 3,345 | 41,813 | 112 / day |
| $10,000 Net Payout (US / Tier-1 Mix) | $2.99 / $2.54 | 3,937 | 49,213 | 131 / day |
| $10,000 Net Payout (Global PPP Mix) | $2.65 avg / $2.25 | 4,445 | 55,563 | 148 / day |

### Free vs. Pro Feature Split
- **Free Tier:** Unlimited recordings up to **20 minutes per session**, dual-channel WASAPI capture, 100% offline Whisper transcription, live `[Decision]` / `[Action]` pins, Markdown (`.md`) export, Copy AI Summary Prompt, and one-click consent notice.
- **Pro Tier ($2.99 One-Time Durable Add-On):** Unlimited recording duration (removes 20-minute cap), cross-meeting SQLite FTS5 full-text vault search, Word (`.docx`) export, and SubRip (`.srt`) subtitle export.

---

## 3. Detailed Functional Requirements

### FR-1: Dual-Channel Zero-Bot Audio Capture
- Capture system output audio ("Remote") via `NAudio` `WasapiLoopbackCapture` and microphone input ("Me") via `WasapiCapture` simultaneously.
- Maintain a silent `WasapiOut` + `SilenceProvider` clock keepalive during active recording so Windows continuously clocks loopback frames during call silence, preventing timestamp drift between "Me" and "Remote" tracks.
- Gracefully fall back to system-audio-only recording if no microphone is attached.
- Automatically resample both streams to 16 kHz 16-bit mono WAV (`MediaFoundationResampler`) and delete raw uncompressed temporary WAV files after resampling.

### FR-2: System-Wide Global Hotkeys & Screen-Share Privacy
- Register global Win32 hotkeys via `RegisterHotKey` + `SetWindowSubclass` (`WM_HOTKEY`) so controls work while Zoom, Microsoft Teams, or Google Meet is focused:
  - `Ctrl + Shift + R` — Toggle Start / Stop recording
  - `Ctrl + Shift + D` — Drop a live `[Decision]` timestamp pin
  - `Ctrl + Shift + A` — Drop a live `[Action]` timestamp pin
- Hide the application window from Zoom, Teams, Meet, and OBS screen captures by default using Win32 `SetWindowDisplayAffinity(hwnd, WDA_EXCLUDEFROMCAPTURE)`, with a user-controlled toggle in the UI.

### FR-3: 100% On-Device Whisper Transcription & On-Demand Models
- Execute speech recognition locally via `Whisper.net` (`whisper.cpp` bindings) with zero audio leaving the PC.
- Support three selectable local model profiles downloaded once into `%LOCALAPPDATA%\QuietLog\Models\`:
  - **Fast (Tiny):** ~75 MB
  - **Balanced (Base):** ~142 MB (default)
  - **Accurate (Small):** ~466 MB (recommended for Indian, European, and multilingual accents)
- Merge live pins, Remote segments, and Me segments chronologically while dropping blank/whitespace-only utterances.

### FR-4: Local Searchable Vault (SQLite FTS5)
- Persist meetings and timestamped segments locally in `%LOCALAPPDATA%\QuietLog\Vault\quietlog.db`.
- Index `Content`, `Speaker`, and `Tag` automatically via a SQLite `FTS5` virtual table (`SegmentsFts`) and insert trigger (`Segments_ai`).
- Sanitize all search input through `FtsQuerySanitizer` (tokenizing alphanumeric terms and quoting each as `"token"*`) so hyphens, quotes, colons, or boolean operators never trigger `SqliteException`.

### FR-5: Offline Exporters & Consent Helper
- **Markdown (`.md`):** Title, Preetam Shenoy attribution, pinned `[Decision]`/`[Action]` summary section, and full timestamped transcript.
- **Word (`.docx`):** Zero-dependency OpenXML `.docx` generator (`System.IO.Compression`) with strict XML escaping (`SecurityElement.Escape`).
- **Subtitles (`.srt`):** Standard `HH:MM:SS,mmm --> HH:MM:SS,mmm` format with speaker prefixes.
- **Copy AI Summary Prompt:** Copies a structured prompt (Key Decisions, Action Items with Owners, Open Risks) plus transcript to the Windows clipboard for users who use local Ollama or corporate LLMs.
- **One-Click Consent Notice:** Copies a polite local-recording disclosure message to clipboard to support two-party recording consent compliance.

### FR-6: Store Licensing & Free-Tier Enforcement
- Check and purchase the $2.99 Durable Add-On (`StoreProAddonId`) via `Windows.Services.Store.StoreContext` with automatic Windows offline license caching.
- Display a non-intrusive warning at 19:00 for Free users and cleanly auto-stop, save, and transcribe at 20:00 with a `SemaphoreSlim` re-entrancy guard preventing duplicate stops.

---

## 4. Non-Functional & Compliance Requirements

- **Performance:** <0.5s cold start, <60 MB idle RAM, ~30 MB MSIX download size (models fetched on demand).
- **Reliability:** All `async void` UI event handlers wrapped in `try/catch`; thread-safe WAV write locks; sanitized Windows export filenames (`FilenameSanitizer`).
- **Packaging & Store Capabilities:** MSIX bundle (`x64` + `ARM64`), `PublisherDisplayName` = `Preetam Shenoy`, capabilities limited to `internetClient` (one-time model download), `microphone`, and `runFullTrust` (WASAPI loopback).
- **Personal Brand:** Consistent *"Built independently by Preetam Shenoy · Zero Bots · Zero Cloud · Zero Subscriptions"* branding across the app footer, exports, and Store listing.

---

## 5. Work Completed So Far & Verification Log

### Deliverables Built
1. **Editorial Market & Strategy Blueprint (`windows-app-blueprint.html`):** Full late-2026 competitive audit across 5 Windows categories, revenue/funnel SVG models, architecture schematic, UI concept, and 30-day launch plan.
2. **Microsoft Store Launch Kit (`QuietLog-Launch-Kit.md`):** Ready-to-paste Microsoft Store listing, 7 ASO keywords, 5-screenshot storyboard, and Day-1 launch posts for Reddit, Hacker News, LinkedIn, and YouTube Shorts/Reels.
3. **Production-Grade v1.1 Solution (`QuietLog-v1.1-Verified.zip`):** Refactored into a clean 3-project `.NET 8` solution:
   - `QuietLog.Core` (`net8.0` library): `TranscriptSegment`, `MeetingSummary`, `FtsQuerySanitizer`, `FilenameSanitizer`, `FreeTierPolicy`, `VaultDatabaseService`, `ExportService`.
   - `QuietLog` (WinUI 3 MSIX app): `App.xaml`/`.cs`, `MainWindow.xaml`/`.cs`, `Package.appxmanifest`, `app.manifest`, `GlobalHotkeyManager.cs`, `WindowPrivacyHelper.cs`, `AudioCaptureService.cs`, `WhisperTranscriptionService.cs`, `StoreLicenseService.cs`, and all 5 Store-sized MSIX PNG icons (`Assets/`).
   - `QuietLog.Tests` (xUnit project): `CoreFeatureTests.cs` covering FTS5 query injection defense, filename sanitization, 20-minute free-tier boundary logic, chronological channel merging, SQLite FTS5 persistence/search, and `.md`/`.srt`/`.docx` export integrity.

### Bugs Identified & Fixed in v1.1 Audit
1. **Missing MSIX Visual Assets (`APPX0702` build blocker):** Generated and verified all 5 required PNG assets (`StoreLogo.png` 50×50, `Square44x44Logo.png` 44×44, `Square150x150Logo.png` 150×150, `Wide310x150Logo.png` 310×150, `SplashScreen.png` 620×300).
2. **WASAPI Loopback Silence Drift:** Added `WasapiOut` + `SilenceProvider` keepalive clock and write locks in `AudioCaptureService.cs`.
3. **SQLite FTS5 Query Injection Crash:** Added `FtsQuerySanitizer` to safely tokenize and quote all user search queries.
4. **Stop/Timer Race Condition & Unhandled Exceptions:** Added `SemaphoreSlim` stop lock, `FilenameSanitizer`, empty-export guards, and `try/catch` blocks on all `async void` handlers in `MainWindow.xaml.cs`.
5. **Untestable Monolithic Project:** Extracted pure domain logic into `QuietLog.Core` (`net8.0`) and added `QuietLog.Tests` (xUnit).

### Verification Status
- **Passed in Sandbox:**
  - All 7 XML/XAML/CSPROJ/MSIX manifest files parsed with 0 errors.
  - All 5 MSIX PNG icon assets verified at exact required pixel dimensions.
  - Live `sqlite3` FTS5 schema, trigger, and hostile-query (`Q3-budget: "approved"`, `AND OR NOT ***`, `---`) tests passed.
  - Live OpenXML `.docx` archive integrity and XML escaping tests passed.
  - All 14 C# source and test files passed static syntax and brace-balance checks.
- **Remaining Steps on Your Windows 11 Machine (requires .NET 8 SDK + Visual Studio 2022):**
  1. Run `dotnet test QuietLog.Tests\QuietLog.Tests.csproj` to execute the xUnit suite.
  2. Open `QuietLog.sln` in Visual Studio 2022 and run **Project -> Packaging -> Associate App with the Store...** using your existing Individual Partner Center account.
  3. Replace `StoreProAddonId` (`9NXXXXXXXXXX`) in `QuietLog/Services/StoreLicenseService.cs` with your $2.99 Durable Add-On Store ID.
  4. Build `Release | x64` + `Release | ARM64`, test live Teams/Zoom WASAPI capture locally, and upload the `.msixbundle` to Partner Center.
