# QuietLog v1.1 — Verified WinUI 3 Solution & xUnit Test Suite

**Publisher:** Preetam Shenoy  
**Architecture:** Clean 3-project solution (`QuietLog.Core`, `QuietLog`, `QuietLog.Tests`)

## Issues Fixed in v1.1 Verification Pass
1. **MSIX Asset Blocker Fixed:** Added all 5 required PNG icons (`StoreLogo`, `Square44x44Logo`, `Square150x150Logo`, `Wide310x150Logo`, `SplashScreen`) in `QuietLog/Assets/` so `MakeAppx` succeeds out of the box.
2. **WASAPI Loopback Drift Fixed:** Added a silent audio clock keepalive (`WasapiOut` + `SilenceProvider`) in `AudioCaptureService.cs` so Windows continuously clocks `WasapiLoopbackCapture` during silence and keeps "Me" and "Remote" timestamps synchronized.
3. **SQLite FTS5 Crash Fixed:** Added `FtsQuerySanitizer` so special characters (`-`, `:`, `"`, `*`, `AND`, `OR`) in the search box never throw `SqliteException`.
4. **Concurrency & Exception Safety Fixed:** Added `_isStopping` re-entrancy lock between the 20-minute timer and Stop button, sanitized export filenames (`FilenameSanitizer`), guarded empty exports, and wrapped all `async void` UI handlers in `try/catch`.
5. **Testable Architecture Added:** Extracted `QuietLog.Core` (`net8.0`) and added `QuietLog.Tests` (18 xUnit unit tests covering FTS5 search, `.docx`/`.md`/`.srt` exporters, free-tier enforcement, and segment merging).

## Run Tests & Build on Windows
```powershell
dotnet test QuietLog.Tests/QuietLog.Tests.csproj
```
Then open `QuietLog.sln` in Visual Studio 2022, associate with your Partner Center app, set `StoreProAddonId` in `StoreLicenseService.cs`, and create your `x64|ARM64` `.msixbundle`.
