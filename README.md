# QuietLog v1.1 — Verified WinUI 3 Solution & xUnit Test Suite

**Publisher:** Preetam Shenoy  
**Architecture:** Clean 3-project solution (`QuietLog.Core`, `QuietLog`, `QuietLog.Tests`)

## Issues Fixed in v1.1 Verification Pass

- The x64 and ARM64 MSIX packages contain the .NET 10 runtime and the required package assets.
- WASAPI microphone and system audio are written as separate 16 kHz mono WAV tracks. QuietLog uses elapsed recording time to account for gaps in capture.
- Vault queries sanitize FTS5 input, and exports sanitize suggested filenames.
- The Stop button and the free-tier timer share a guard against concurrent transcription.
- The xUnit suite covers search, export, free-tier enforcement, localization, and audio track writing.

See [PROGRESS.md](PROGRESS.md) for verification results and remaining release work, and [STORE-UPLOAD-PROCEDURE.md](STORE-UPLOAD-PROCEDURE.md) for the step-by-step Partner Center submission, which another assistant can follow on its own.

## Run Tests & Build on Windows
```powershell
dotnet test QuietLog.Tests/QuietLog.Tests.csproj
```
Build with a Windows toolchain that supports .NET 10. Associate the package with the app in Partner Center and configure the durable Pro add-on. Pass its product Store ID as `-p:QuietLogProStoreId=<Store-ID>` when building the Store package. The purchase button is hidden in builds without this property. The Microsoft Store purchase dialog displays the current price.

Before submission, verify the signed package on clean x64 and ARM64 PCs. Test first-run model download, offline recording with a cached model, microphone and system capture, device disconnection, the free cap, and purchase and license restoration under a Store test account. Publish a privacy policy and enter its URL in Partner Center.

## Privacy disclosure draft

QuietLog captures microphone input and system audio when you start recording. It transcribes the captured audio on your PC and stores transcripts and meeting metadata in a local SQLite vault. It downloads speech models when the selected model is missing. The download does not include your audio or transcripts. Microsoft Store handles Pro purchases and license checks.

QuietLog attempts to remove temporary audio after the transcript is saved. If capture or transcription fails, audio may remain in the QuietLog Sessions folder under your Windows local app data. Exported files and clipboard contents are under your control and can be shared by other apps you use. You can remove QuietLog's locally stored data by closing QuietLog and deleting its local data folder. Before publishing this disclosure, add the publisher's support contact and verify the details against the release package.
