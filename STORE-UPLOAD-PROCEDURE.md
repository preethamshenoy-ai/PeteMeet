# QuietLog: Microsoft Store (Partner Center) upload procedure

**Last updated:** 2026-12-03
**Folder:** `C:\Users\preetamshenoy\Programming\SpyLog`
**Repository:** https://github.com/preethamshenoy-ai/PeteMeet (working branch `feat/quietlog-v1.1`, PR #1 open into `main`)

This file is the single source for getting QuietLog into the Microsoft Store. It is written so that another AI assistant (for example ChatGPT) or the publisher can continue the work when Claude is not available. Every command below was run on this PC on 2026-11-29 unless a step says otherwise.

## Handoff prompt for ChatGPT

Paste this into ChatGPT, followed by this whole file if ChatGPT cannot read files on this PC:

```text
You are continuing the Microsoft Store submission of QuietLog, a WinUI 3 desktop app.
The procedure is in STORE-UPLOAD-PROCEDURE.md in C:\Users\preetamshenoy\Programming\SpyLog.
Read all of it before doing anything. Follow section 1 ("Rules for the assistant") exactly.
Start at section 2 ("Where things stand"), tell me the first step that is not done,
and say whether it is a step for you or a step only I can do. Do one step at a time,
show me the output of every command, and add a line to the submission log (section 10)
after each step.
```

## 1. Rules for the assistant

1. **The publisher signs in.** Never type a password, verification code, payment, tax or bank detail, and never accept an agreement or terms on the publisher's behalf. If Partner Center asks for any of these, stop and hand over to the publisher.
2. **Never click a final button without a yes in chat.** This covers *Submit for certification* (app and add-on), *Publish now*, creating or publishing a website or repository, and deleting anything in Partner Center. Ask first, naming exactly what will happen.
3. **Don't change app code.** The only files you may edit are `QuietLog\Package.appxmanifest` (identity and version only, as described in section 5), this file and `PROGRESS.md`. If a build, test or certification failure needs a code change, stop and describe the change instead.
4. **Git:** work on `feat/quietlog-v1.1` (or the branch the publisher names). Don't push, merge PR #1 or commit unless the publisher asks.
5. **Upload only the two `QuietLog_*.msix` files** from section 6. Never upload the `Microsoft.WindowsAppRuntime.*.msix` files in the `Dependencies` folders; the Store installs that runtime itself.
6. **Write only what is true.** Store text must match what the app does in the smoke test (section 7). Don't name other companies' products (Zoom, Teams, Meet, Otter, etc.) in search terms or titles. ScreenCue failed certification once (policy 10.1.3) for a search term that named another product.
7. **When anything differs from this file** (a Partner Center screen, an error, a value), stop, quote what you see, and ask. Don't guess.
8. **Log every step** in section 10 with the date, who did it and the result.

## 2. Where things stand (2026-11-29)

| Item | State |
|---|---|
| Code | PR #1 (`feat/quietlog-v1.1`) has the Store-readiness changes and is **not merged**. 40 of 40 tests pass. Follow-up certification fixes are present in the working tree but are not committed or pushed. |
| Product name reserved in Partner Center | **Done 2026-12-03:** `QuietLog: Offline Meeting Notes`, Store ID `9MXBR716LQJP`, status *In draft*. Partner Center drops the reservation unless the app is submitted within three months (by about 2027-03-03). |
| Package identity in the manifest | **Placeholder** (`Name="PreetamShenoy.QuietLog"`, `Publisher="CN=PreetamShenoy"`). The Partner Center values are in section 10; section 5 puts them in the manifest once the working tree is clean. |
| QuietLog Pro add-on | **Not created.** The app hides *Unlock Pro* until a build has its Store ID. |
| Privacy policy and support pages | **Not published.** A draft is in [README.md](README.md#privacy-disclosure-draft). |
| Upload packages | Only test builds exist, with the placeholder identity. **Not uploadable.** |
| Windows App Certification Kit | **Not run.** |
| Installed-app testing (capture, transcription, purchase) | **Not done.** |
| Store screenshots | **None.** |

Do the steps in this order: section 3 (publisher), section 4 (publisher), section 5, section 6, section 7, section 8 (publisher reviews), section 9.

## 3. Fixed facts

| Field | Value |
|---|---|
| Partner Center account | The publisher's **Individual** developer account, the same one that publishes ScreenCue and NeuroOrbit |
| Publisher display name | `Preetam Shenoy` |
| Publisher (expected) | `CN=9EB9AD0D-A7E1-41FE-9350-58CBA5BDD1DC`, the value NeuroOrbit uses from the same account. **Copy the real value from Partner Center**; don't rely on this one. |
| Package display name in the manifest | `QuietLog: Offline Meeting Notes` (Start menu name: `QuietLog`) |
| Package version | `1.0.0.0` for the first submission. The fourth number must stay `0`. |
| Architectures | x64 and ARM64, one `.msix` each, uploaded in the same submission |
| Minimum Windows | Windows 10 version 2004 (10.0.19041) |
| Capabilities | `internetClient` (speech model download), `microphone`, `runFullTrust` (restricted; needs the justification in section 8) |
| App price | Free |
| Pro add-on | Durable, USD 2.99, one-time (from the PRD) |
| Free tier | Each recording stops at 20 minutes, with a warning at 19 minutes. Vault search and `.docx` / `.srt` export are Pro only. |
| Pro unlocks | No recording time limit, search across saved meetings, `.docx` and `.srt` export |
| Speech models | Downloaded on first use from Hugging Face (`huggingface.co/sandrohanea/whisper.net`) to `%LOCALAPPDATA%\QuietLog\Models`. Fast 75 MB, Balanced 142 MB (default), Accurate 466 MB. |
| Local data | Vault: `%LOCALAPPDATA%\QuietLog\Vault\quietlog.db`. Temporary audio: `%LOCALAPPDATA%\QuietLog\Sessions`. |
| Package size | About 48 MB (x64) and 46 MB (ARM64), because the .NET 10 runtime is included |

## 4. Partner Center setup (publisher only)

Sign in at https://partner.microsoft.com/dashboard with the Individual account.

1. **Reserve the name.** *Apps and games* > *New product* > *MSIX or PWA app*. Reserve `QuietLog: Offline Meeting Notes`, the display name already in the manifest. If that name is taken, reserve another and tell the assistant, which will change `DisplayName` in the manifest to match. If Partner Center later rejects the package because a display name doesn't match a reserved name, reserve `QuietLog` as well.
2. **Copy the identity.** *Product management* > *Product identity*. Copy these values into section 10 (they are not secret; they ship inside every package):
   - `Package/Identity/Name`
   - `Package/Identity/Publisher`
   - `Package/Properties/PublisherDisplayName`
   - Store ID and Package Family Name
3. **Create the Pro add-on.** On the QuietLog product: *Add-ons* > *Create a new add-on*.
   - Product type: **Durable**. Product ID: `quietlog_pro`. The product ID can't be changed later and customers never see it.
   - After it is created, copy the add-on's **Store ID** (12 characters, starts with `9`) into section 10. The build needs it.
   - Add-on submission: *Properties*: product lifetime **Forever**, and the content type that best fits a feature unlock (record your choice in section 10). *Pricing and availability*: base price **USD 2.99**. *Store listings* (English, United States): title `QuietLog Pro`, description: "Removes the 20-minute recording limit and adds search across your saved meetings, plus Word (.docx) and subtitle (.srt) export. One-time purchase."
   - Submit the add-on when the app is submitted (section 9). Until the add-on is live, *Unlock Pro* in the app opens a purchase that fails.
4. **Publish a privacy policy and a support page.** Store policy 10.5.1 requires a privacy policy for apps that capture audio, and Partner Center requires one for `runFullTrust` apps. ScreenCue and NeuroOrbit use GitHub Pages sites under `preethamshenoy-ai` (for example `preethamshenoy-ai/neuroorbit-site`). The assistant may draft `privacy.html` and `support.html` from the [README draft](README.md#privacy-disclosure-draft), but publishing them is the publisher's decision (rule 2). The policy must also:
   - name Hugging Face as the source of the speech model download, and say the download sends no audio or transcripts;
   - give the support contact. Use the support email the publisher uses for the other apps (it is in `..\IQ-Enhancer\STORE.md`), or ask.
   Record both URLs in section 10.
5. **Trademark search.** Before launch, search "QuietLog" in the USPTO trademark search, WIPO's Global Brand Database and the trademark office where the publisher is based. A web search is not a clearance.

## 5. Put the Partner Center identity in the manifest (assistant)

Prerequisites: section 4 steps 1 and 2 are done and the values are in section 10.

1. Check the working tree, then record the commit you are packaging:

   ```powershell
   Set-Location C:\Users\preetamshenoy\Programming\SpyLog
   git status --short
   git rev-parse --short HEAD
   ```

   `git status --short` should print nothing. If it prints files, stop and ask.

2. In [QuietLog/Package.appxmanifest](QuietLog/Package.appxmanifest), change only these attributes to the Partner Center values:

   ```xml
   <Identity
     Name="<Package/Identity/Name>"
     Publisher="<Package/Identity/Publisher>"
     Version="1.0.0.0" />

   <Properties>
     <DisplayName>QuietLog: Offline Meeting Notes</DisplayName>   <!-- must equal a reserved name -->
     <PublisherDisplayName>Preetam Shenoy</PublisherDisplayName>  <!-- must equal Partner Center -->
   ```

   For a later update, raise `Version` (for example `1.0.1.0`). The Store rejects a version it has already received, and the fourth number must be `0`.

3. Confirm the placeholder is gone. This must print nothing:

   ```powershell
   Select-String -Path QuietLog\Package.appxmanifest -Pattern 'Publisher="CN=PreetamShenoy"'
   ```

There is no Visual Studio on this PC, so *Associate App with the Store* (mentioned in the PRD) is not available. Editing the manifest by hand does the same thing.

## 6. Build the upload packages (assistant)

Prerequisites: section 5 is done and you have the Pro add-on Store ID. .NET SDK 10.0.103 is installed; the Windows SDK build tools come from NuGet.

1. Run the tests:

   ```powershell
   dotnet test QuietLog.Tests\QuietLog.Tests.csproj
   ```

   Expect a line with `Failed: 0` and `Passed: 40`. Stop if anything fails.

2. Build both packages. Put the real add-on Store ID in the first line:

   ```powershell
   $StoreId = '9XXXXXXXXXXX'   # QuietLog Pro add-on Store ID from section 10
   $Out = Join-Path (Get-Location) 'QuietLog\AppPackages\Store'
   if (Test-Path -LiteralPath $Out) { Remove-Item -LiteralPath $Out -Recurse -Force }
   foreach ($Platform in 'x64', 'ARM64') {
       dotnet build QuietLog\QuietLog.csproj -c Release -p:Platform=$Platform `
           -p:GenerateAppxPackageOnBuild=true -p:AppxPackageSigningEnabled=false -p:AppxBundle=Never `
           -p:QuietLogProStoreId=$StoreId "-p:AppxPackageDir=$Out\$Platform\" `
           --no-incremental --nologo -v:minimal
       if ($LASTEXITCODE -ne 0) { throw "Build failed for $Platform" }
   }
   ```

   Each architecture takes about 30 seconds on this PC. The packages are unsigned on purpose: Partner Center signs them. The output lands in:

   - `QuietLog\AppPackages\Store\x64\QuietLog_1.0.0.0_x64_Test\QuietLog_1.0.0.0_x64.msix`
   - `QuietLog\AppPackages\Store\ARM64\QuietLog_1.0.0.0_arm64_Test\QuietLog_1.0.0.0_arm64.msix`

   `_Test` is only the folder name the build tools use; these are the files to upload. `QuietLog\AppPackages` is ignored by git.

   Two messages are expected and harmless:
   - `Path to mspdbcmf.exe could not be found. A symbols package will not be generated.` Symbols packages are optional.
   - Don't add `-p:UapAppxPackageBuildMode=StoreUpload`. With the `dotnet` command it fails on both architectures (`WinAppSdkCreateAppStoreContainer` cannot load `System.Security.Permissions`). Partner Center accepts the plain `.msix` files instead.

3. Check both packages. This reads the identity from inside each `.msix` and confirms the add-on Store ID was built into the app:

   ```powershell
   Add-Type -AssemblyName System.IO.Compression.FileSystem
   Get-ChildItem -LiteralPath $Out -Recurse -Filter 'QuietLog_*.msix' |
     Where-Object { $_.DirectoryName -notmatch '\\Dependencies(\\|$)' } |
     ForEach-Object {
       $zip = [IO.Compression.ZipFile]::OpenRead($_.FullName)
       try {
         $reader = New-Object IO.StreamReader($zip.GetEntry('AppxManifest.xml').Open())
         [xml]$m = $reader.ReadToEnd(); $reader.Close()
         $buffer = New-Object IO.MemoryStream
         $dll = $zip.GetEntry('QuietLog.dll').Open(); $dll.CopyTo($buffer); $dll.Close()
         $hasId = [Text.Encoding]::ASCII.GetString($buffer.ToArray()).Contains($StoreId)
       } finally { $zip.Dispose() }
       [pscustomobject]@{
         File        = $_.FullName
         SizeMB      = [math]::Round($_.Length / 1MB, 1)
         Name        = $m.Package.Identity.Name
         Publisher   = $m.Package.Identity.Publisher
         Version     = $m.Package.Identity.Version
         Arch        = $m.Package.Identity.ProcessorArchitecture
         DisplayName = $m.Package.Properties.DisplayName
         ProIdInside = $hasId
       }
     } | Format-List
   ```

   Both entries must show the Partner Center `Name` and `Publisher`, the intended `Version`, arch `x64` and `arm64`, and `ProIdInside : True`. If `ProIdInside` is `False`, the build did not receive the Store ID and *Unlock Pro* will be hidden. Rebuild and don't upload.

## 7. Test before uploading (assistant runs, publisher watches)

1. **Windows App Certification Kit**, from an *administrator* PowerShell window in the repository folder:

   ```powershell
   Set-Location C:\Users\preetamshenoy\Programming\SpyLog
   $appcert = 'C:\Program Files (x86)\Windows Kits\10\App Certification Kit\appcert.exe'
   $msix = Get-ChildItem -LiteralPath 'QuietLog\AppPackages\Store\x64' -Recurse -Filter 'QuietLog_*_x64.msix' |
     Where-Object { $_.DirectoryName -notmatch '\\Dependencies(\\|$)' } | Select-Object -First 1
   $report = (Join-Path (Get-Location) 'QuietLog\AppPackages\Store\wack-report-x64.xml')
   & $appcert reset
   & $appcert test -appxpackagepath $msix.FullName -reportoutputpath $report
   if ($LASTEXITCODE -eq 1) { & $appcert finalizereport -reportfilepath $report }
   $r = ([xml](Get-Content -LiteralPath $report -Raw)).REPORT
   "Overall: $($r.OVERALL_RESULT)   Partial run: $($r.PARTIAL_RUN)"
   ```

   The kit is installed on this PC, but this step has not been run for QuietLog yet. You need `Overall: PASS` with `Partial run: FALSE`. Read the warnings as well. Only the x64 package can be tested on this PC; ARM64 needs an Arm PC. Rebuilding (section 6) deletes the report.

2. **Install and smoke test** (Developer Mode is on). Unsigned packages can't be installed by double-clicking, but Windows can register the unpacked package. NeuroOrbit's `Install-Local.ps1` uses the same method:

   ```powershell
   Set-Location C:\Users\preetamshenoy\Programming\SpyLog
   Add-Type -AssemblyName System.IO.Compression.FileSystem
   $msix = Get-ChildItem -LiteralPath 'QuietLog\AppPackages\Store\x64' -Recurse -Filter 'QuietLog_*_x64.msix' |
     Where-Object { $_.DirectoryName -notmatch '\\Dependencies(\\|$)' } | Select-Object -First 1
   $dir = Join-Path $env:LOCALAPPDATA 'QuietLog-LocalTest'
   if (Test-Path -LiteralPath $dir) { Remove-Item -LiteralPath $dir -Recurse -Force }
   [IO.Compression.ZipFile]::ExtractToDirectory($msix.FullName, $dir)
   Add-AppxPackage -Register (Join-Path $dir 'AppxManifest.xml')
   ```

   Then start QuietLog from the Start menu, not from a build folder, and check:
   - *Start Recording* shows the "Before recording" consent dialog, and *Cancel* doesn't record.
   - The first recording downloads the selected model and shows progress.
   - Play any audio and speak for about 30 seconds, then *Stop and transcribe*. The transcript shows "Me" and "Remote" lines and the meeting appears in the vault.
   - With the model downloaded, turn off Wi-Fi and record again. Transcription must still work. This backs the "works offline after the first download" claim.
   - *Export .md* and *Copy AI Prompt* work.
   - *Unlock Pro* appears. Don't buy anything: the add-on is not live yet, so the purchase is expected to fail.

   Uninstall this copy afterwards, because it uses the same identity as the Store app:

   ```powershell
   Get-AppxPackage -Name '<Package/Identity/Name>' | Remove-AppxPackage
   ```

   If `Add-AppxPackage` reports a missing dependency, install `Dependencies\x64\Microsoft.WindowsAppRuntime.1.8.msix` from the package's `_Test` folder first. Version 1.8 is already installed on this PC.

3. **Screenshots** for the listing, taken from the installed copy: at least one, ideally four, PNG, 1366 × 768 or larger. Use a short sample recording made for the purpose. No real meeting content, names or email addresses. Save them outside `AppPackages` (rebuilds delete that folder), for example in `C:\Users\preetamshenoy\Programming\SpyLog\StoreAssets`, and record the folder in section 10.

## 8. Fill in the submission (assistant drafts, publisher reviews)

On the QuietLog product: *Start your submission*. Every section must show *Complete* before you submit.

**Pricing and availability:** Free. Markets: all, unless the publisher says otherwise. Visibility: public and discoverable. Publish timing: for this first release, *Don't publish this submission until I select Publish now*, so the publisher can check that the add-on is live first.

**Properties**
- Category: **Productivity**.
- Privacy policy URL, website and support contact: from section 4 step 4.
- Product declarations: leave the defaults. Don't tick the accessibility declaration unless accessibility testing was done.
- Additional system requirements: "Internet connection for the first speech model download (75 MB to 466 MB, depending on the model). A microphone to record your side of the conversation."

**Age ratings:** complete the IARC questionnaire truthfully. QuietLog is a productivity app. It has no chat or user-to-user interaction, doesn't share location or personal data, and **does** offer an in-app purchase (QuietLog Pro). The publisher ticks the IARC terms box.

**Packages:** drag in both `.msix` files from section 6 (about 48 MB and 46 MB). Wait until both show *Validated*. Device families: **Windows 10/11 Desktop** only. Don't let Microsoft add future device families.

**Store listings: English (United States).** The package also contains German, Spanish, French, Hindi and Japanese. If Partner Center marks those listings as required, stop and ask the publisher; don't machine-translate without a yes.

- **Product name:** `QuietLog: Offline Meeting Notes`
- **Description** (draft; check every sentence against the smoke test):

  > QuietLog records your meetings and turns them into searchable notes on your own PC. No meeting bot joins your call, and your audio and transcripts are not uploaded.
  >
  > QuietLog captures your microphone and your PC's audio output as separate tracks, so the transcript shows what you said ("Me") and what you heard ("Remote"). Pin decisions and action items while you talk, then export your notes.
  >
  > The first recording downloads a speech model (75 MB to 466 MB, depending on the model you choose). After that, recording and transcription work offline.
  >
  > Free: recordings of up to 20 minutes each, decision and action pins, Markdown export, a ready-made summary prompt you can paste into the AI tool you choose, and a consent notice you can send to participants.
  >
  > QuietLog Pro (one-time purchase): no time limit, search across all your saved meetings, and Word (.docx) and subtitle (.srt) export.
  >
  > QuietLog doesn't notify other participants. Tell everyone in the meeting that you are recording, and get any consent the law requires where you and they are.

- **Product features:**
  - Records your microphone and system audio as separate tracks
  - Transcribes on your PC, with no meeting bot and no upload
  - Choice of three speech models: Fast, Balanced and Accurate
  - Decision and action pins during a recording
  - Local meeting vault (search across meetings with Pro)
  - Markdown export; Word and subtitle export with Pro
  - Consent notice and summary prompt, copied to the clipboard in one click
- **Search terms** (up to 7): `meeting notes`, `transcription`, `meeting recorder`, `speech to text`, `offline transcription`, `voice recorder`, `minutes`
- **Screenshots:** from section 7 step 3.
- **Store logo:** optional. Without one the Store uses the package logo; check how it looks in the preview.
- **Copyright:** `© 2026 Preetam Shenoy`. **Developed by:** `Preetam Shenoy`.

Don't use "100% offline" in the listing: the first run needs internet for the model download.

**Submission options**
- *Restricted capabilities* justification for `runFullTrust`:

  > QuietLog is a WinUI 3 desktop app packaged with MSIX. runFullTrust is the standard capability for packaged desktop apps; QuietLog uses it to capture the PC's audio output (WASAPI loopback) alongside the microphone while the user records. Its only network use is the one-time download of speech model files. Audio and transcripts stay on the PC.

- *Notes for certification*:

  > No account is needed. Select Start Recording; a dialog explains that QuietLog captures the microphone and system audio, and Continue starts recording. The first recording downloads the selected speech model (Balanced, 142 MB, by default), so an internet connection is needed once. Play any audio or speak for 30 seconds, then select Stop and transcribe; the transcript appears and the meeting is saved in the local vault. Free recordings stop automatically at 20 minutes. Unlock Pro opens the Microsoft Store purchase dialog for the QuietLog Pro durable add-on, which removes the limit and enables vault search and .docx/.srt export. The "Hidden on Share" toggle is off by default; it only excludes QuietLog's own window from screen capture.

## 9. Submit and release (publisher clicks; assistant may prepare)

1. Show the publisher the completed submission and the add-on submission. Wait for a yes in chat (rule 2).
2. The publisher selects *Submit for certification* on the app and on the add-on.
3. Certification usually takes a few business days. Partner Center emails the result.
   - **If it fails,** copy the report into section 10. Fix only what the report names. If the fix needs a code change, stop (rule 3). Then raise the version (section 5 step 2), rebuild (section 6) and resubmit.
4. When both have passed, check that the add-on shows as live, then the publisher selects *Publish now*.
5. After release, on a clean x64 PC and, if available, an Arm PC: install from the Store, run the section 7 smoke test again, buy Pro once, then install on a second PC with the same Microsoft account and check that Pro is restored.
6. Record the Store link (`https://apps.microsoft.com/detail/<Store ID>`) in section 10 and update `PROGRESS.md`.

## 10. Submission log

Values to record:

| Field | Value |
|---|---|
| Reserved name(s) | `QuietLog: Offline Meeting Notes` (2026-12-03) |
| Package/Identity/Name | `PreetamShenoy.QuietLogOfflineMeetingNotes` |
| Package/Identity/Publisher | `CN=9EB9AD0D-A7E1-41FE-9350-58CBA5BDD1DC` (PublisherDisplayName `Preetam Shenoy`) |
| App Store ID / Package Family Name | `9MXBR716LQJP` / `PreetamShenoy.QuietLogOfflineMeetingNotes_2rp36cd9831vm` |
| Pro add-on Store ID / content type chosen | |
| Privacy policy URL / support URL | |
| Commit packaged | |
| Screenshot folder | |
| Store link | `https://apps.microsoft.com/detail/9MXBR716LQJP` (live only after release) |

| Date | Who | Step | Result |
|---|---|---|---|
| 2026-11-29 | Claude | Ran the section 6 test, build and check blocks with a test Store ID, output in a temporary folder | Tests 40 of 40 passed. Both `.msix` files built in about 30 seconds each (47.8 MB x64, 46.2 MB arm64). The check showed the placeholder identity, `1.0.0.0`, x64 and arm64, and `ProIdInside : True`. These test packages are not uploadable. Sections 7 to 9 have not been run. |
| 2026-11-29 | Claude | Tried `UapAppxPackageBuildMode=StoreUpload` with `dotnet build` | Fails on x64 and ARM64 (`System.Security.Permissions` not found); switched to plain `.msix` upload |
| 2026-12-03 | Codex | Corrected Store-facing copy and localized consent/recovery UI | Removed the inaccurate `100% Offline` claim before the first model download, localized the consent dialog and recovery messages in all six supported languages, and removed the v1.1 footer mismatch. Changes are local only; Partner Center setup and submission remain undone. |
| 2026-12-03 | Codex | Attempted to open Partner Center to begin setup | Browser attachment was blocked by the desktop session's network-policy requirement. No Partner Center account changes were made. |
| 2026-12-03 | Claude | Reviewed the uncommitted Codex fixes, ran the tests and an x64 Release build | The 8 new strings are in all six `.resx` files and the status and footer changes are in all six `.resw` files. No hard-coded UI strings remain in `MainWindow.xaml.cs`. Tests 40 of 40 passed; the app built with 0 warnings and 0 errors. One wording point for the publisher: the footer still says "Zero Cloud" although the speech model downloads from Hugging Face. Changes are still uncommitted. |
| 2026-12-03 | Claude | Opened Partner Center in the publisher's signed-in Chrome, *Apps and games* overview (read only) | 4 products listed, none is QuietLog. The name is not reserved. Hidden products (*Show/hide products*) were not checked. No changes made. |
| 2026-12-03 | Claude, on the publisher's yes in chat | Section 4 step 1: *New product* > *MSIX or PWA app*, reserved `QuietLog: Offline Meeting Notes` | Name was available and is reserved. Product is *In draft*, Store ID `9MXBR716LQJP`. |
| 2026-12-03 | Claude | Section 4 step 2: copied *Product identity* into the values table | Publisher matches the NeuroOrbit value. `Name` differs from the manifest placeholder (`PreetamShenoy.QuietLog`). Manifest not edited yet: section 5 needs a clean working tree first. |

## Known gaps to decide before submitting

These came up while writing this procedure. They are the publisher's call, and none blocks the upload by itself:

- The app still needs a clean signed-package smoke test after the Partner Center identity and add-on Store ID are configured.
- No recording recovery after an app restart, and no automatic switch when the audio device changes (from `PROGRESS.md`).
