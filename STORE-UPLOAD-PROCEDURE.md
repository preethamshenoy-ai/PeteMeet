# Sotto (code name QuietLog): Microsoft Store (Partner Center) upload procedure

**Last updated:** 2026-12-04
**Folder:** `C:\Users\preetamshenoy\Programming\SpyLog`
**Repository:** https://github.com/preethamshenoy-ai/PeteMeet (working branch `feat/quietlog-v1.1`, PR #1 open into `main`)

This file is the single source for getting QuietLog into the Microsoft Store. It is written so that another AI assistant (for example ChatGPT) or the publisher can continue the work when Claude is not available. Every command below was run on this PC on 2026-11-29 unless a step says otherwise.

## Handoff prompt for ChatGPT

Paste this into ChatGPT, followed by this whole file if ChatGPT cannot read files on this PC:

```text
You are continuing the Microsoft Store submission of Sotto (called QuietLog in the code), a WinUI 3 desktop app.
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

## 2. Where things stand (2026-12-04)

| Item | State |
|---|---|
| Code | PR #1 (`feat/quietlog-v1.1`) is **not merged**. The branch is pushed up to `d2c8d4f` (long-silence transcription fix, FTS5 secure-delete, Whisper.net NoAvx runtime). 64 of 64 tests pass. The rename to Sotto (2026-12-04) is **not committed**. |
| Product name reserved in Partner Center | **Done 2026-12-03:** `QuietLog: Offline Meeting Notes`, Store ID `9MXBR716LQJP`, status *In draft*. Partner Center drops the reservation unless the app is submitted within three months (by about 2027-03-03). **Renamed 2026-12-04 to `Sotto: Private Meeting Notes`:** the manifest and the app use the new name, but it is **not reserved yet**. The publisher reserves it on the same product (section 4 step 1) before uploading, or Partner Center rejects the packages. |
| Package identity in the manifest | **Done 2026-12-03** (section 5): `Name` and `Publisher` now match Partner Center. Committed in `5acc98c`. |
| QuietLog Pro add-on | **Created 2026-12-03**, durable, product ID `quietlog_pro`, Store ID `9NDN6R05SQR6`. Submission 1 is a draft: *Pricing and availability* and *Store listings* are complete (but the listing title still says `QuietLog Pro`: change it to `Sotto Pro`); *Properties* is incomplete until the privacy policy URL exists; *Age ratings* not started. **Not submitted.** |
| Privacy policy and support pages | **Drafted 2026-12-03, renamed to Sotto 2026-12-04, not published.** [docs/site](docs/site) has `index.html`, `privacy.html` and `support.html`. Publishing them is the publisher's decision (rule 2). |
| Upload packages | **Rebuilt 2026-12-04** (section 6) from `d2c8d4f` plus the uncommitted Sotto rename, in `QuietLog\AppPackages\Store`, with the Partner Center identity and the Pro add-on Store ID. Not uploaded. Sections 7 and 8 come first, and the new name must be reserved. |
| Windows App Certification Kit | **x64: PASS** on 2026-12-04 (`Partial run: FALSE`) for the current Sotto package. 23 of 24 tests pass; the one failure is the optional *Blocked executables* test, the same as on 2026-12-03 (see section 10). ARM64 not tested: it needs an Arm PC. |
| Installed-app testing (capture, transcription, purchase) | **In progress** (section 7 step 2). The test copy was uninstalled on 2026-12-04 so the kit could run: install the current x64 package again (section 7 step 2) to continue, and download a speech model again. Model download, cancel, recording, transcription and the meeting view work. Still to check: system audio in the *Remote* track, *Cancel* in the consent dialog, offline recording, *Export*, *Copy AI prompt*, *Reset*. |
| Store screenshots | **None.** |

Do the steps in this order: section 3 (publisher), section 4 (publisher), section 5, section 6, section 7, section 8 (publisher reviews), section 9.

## 3. Fixed facts

| Field | Value |
|---|---|
| Partner Center account | The publisher's **Individual** developer account, the same one that publishes ScreenCue and NeuroOrbit |
| Publisher display name | `Preetam Shenoy` |
| Publisher (expected) | `CN=9EB9AD0D-A7E1-41FE-9350-58CBA5BDD1DC`, the value NeuroOrbit uses from the same account. **Copy the real value from Partner Center**; don't rely on this one. |
| Package display name in the manifest | `Sotto: Private Meeting Notes` (Start menu name: `Sotto`), since 2026-12-04; before that `QuietLog: Offline Meeting Notes`. These keep the old name, and customers don't see them: the package identity `Name` (`PreetamShenoy.QuietLogOfflineMeetingNotes`), the Store ID, the add-on product ID `quietlog_pro`, the project and namespace names, and the app data folder `QuietLog` (renaming it would orphan saved meetings). |
| Package version | `1.0.0.0` for the first submission. The fourth number must stay `0`. |
| Architectures | x64 and ARM64, one `.msix` each, uploaded in the same submission |
| Minimum Windows | Windows 10 version 2004 (10.0.19041) |
| Capabilities | `internetClient` (speech model download), `microphone`, `runFullTrust` (restricted; needs the justification in section 8) |
| App price | Free |
| Pro add-on | `Sotto Pro`: durable, USD 2.99, one-time (from the PRD) |
| Free tier | Each recording stops at 20 minutes, with a warning at 19 minutes. Vault search and `.docx` / `.srt` export are Pro only. |
| Pro unlocks | No recording time limit, search across saved meetings, `.docx` and `.srt` export |
| Speech models | Downloaded on first use from Hugging Face (`huggingface.co/sandrohanea/whisper.net`) to `%LOCALAPPDATA%\QuietLog\Models`. Fast 75 MB, Balanced 142 MB (default), Accurate 466 MB. |
| Local data | The app writes to `%LOCALAPPDATA%\QuietLog`, but Windows redirects that for the packaged app. On disk (confirmed 2026-12-03): `%LOCALAPPDATA%\Packages\PreetamShenoy.QuietLogOfflineMeetingNotes_2rp36cd9831vm\LocalCache\Local\QuietLog`, with `Vault\quietlog.db`, `Models` and `Sessions` (temporary audio). |
| Package size | About 48 MB (x64) and 46 MB (ARM64), because the .NET 10 runtime is included |

## 4. Partner Center setup (publisher only)

Sign in at https://partner.microsoft.com/dashboard with the Individual account.

1. **Reserve the name.** *Apps and games* > *New product* > *MSIX or PWA app*. Reserve `QuietLog: Offline Meeting Notes`, the display name already in the manifest. If that name is taken, reserve another and tell the assistant, which will change `DisplayName` in the manifest to match. If Partner Center later rejects the package because a display name doesn't match a reserved name, reserve `QuietLog` as well.
   **Rename (2026-12-04):** the product is now `Sotto: Private Meeting Notes`. On the existing product, reserve that name as well (*Product management* > *Manage app names*). The Store ID and package identity stay the same. If the name is taken, tell the assistant, which will change `DisplayName` in the manifest and the app strings. If Partner Center rejects the package because the Start menu name `Sotto` isn't reserved, reserve `Sotto` as well.
2. **Copy the identity.** *Product management* > *Product identity*. Copy these values into section 10 (they are not secret; they ship inside every package):
   - `Package/Identity/Name`
   - `Package/Identity/Publisher`
   - `Package/Properties/PublisherDisplayName`
   - Store ID and Package Family Name
3. **Create the Pro add-on.** On the QuietLog product: *Add-ons* > *Create a new add-on*.
   - Product type: **Durable**. Product ID: `quietlog_pro`. The product ID can't be changed later and customers never see it.
   - After it is created, copy the add-on's **Store ID** (12 characters, starts with `9`) into section 10. The build needs it.
   - Add-on submission: *Properties*: product lifetime **Forever**, and the content type that best fits a feature unlock (record your choice in section 10). *Pricing and availability*: base price **USD 2.99**. *Store listings* (English, United States): title `Sotto Pro`, description: "Removes the 20-minute recording limit and adds search across your saved meetings, plus Word (.docx) and subtitle (.srt) export. One-time purchase."
   - Submit the add-on when the app is submitted (section 9). Until the add-on is live, *Get Pro* in the app opens a purchase that fails.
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
     <DisplayName>Sotto: Private Meeting Notes</DisplayName>   <!-- must equal a reserved name -->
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

   Expect a line with `Failed: 0` and `Passed: 64`. Stop if anything fails.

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

   Both entries must show the Partner Center `Name` and `Publisher`, the intended `Version`, arch `x64` and `arm64`, and `ProIdInside : True`. If `ProIdInside` is `False`, the build did not receive the Store ID and the *QuietLog Pro* card will be hidden. Rebuild and don't upload.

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

   Then start Sotto from the Start menu, not from a build folder, and check:
   - With a model that isn't downloaded, *Start recording* is greyed out with "Available when the speech model is ready". *Download* shows a progress bar; *Cancel* stops it and leaves no partial file.
   - *Start recording* shows the "Before recording" consent dialog, and *Cancel* doesn't record.
   - Play any audio and speak for about 30 seconds, then *Stop and transcribe*. While recording, the *Me* and *Remote* bars move. The transcript shows "Me" and "Remote" lines and the meeting opens and appears under *Your meetings*.
   - With the model downloaded, turn off Wi-Fi and record again. Transcription must still work. This backs the "works offline after the first download" claim.
   - *Export* > *Markdown (.md)* and *Copy AI prompt* work.
   - The *Sotto Pro* card and *Get Pro* appear. Don't buy anything: the add-on is not live yet, so the purchase is expected to fail.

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

- **Product name:** `Sotto: Private Meeting Notes`
- **Description** (draft; check every sentence against the smoke test):

  > Sotto records your meetings and turns them into searchable notes on your own PC. No meeting bot joins your call, and your audio and transcripts are not uploaded.
  >
  > Sotto captures your microphone and your PC's audio output as separate tracks, so the transcript shows what you said ("Me") and what you heard ("Remote"). Pin decisions and action items while you talk, then export your notes.
  >
  > Before your first recording, Sotto downloads a speech model once (75 MB to 466 MB, depending on the model you choose). After that, recording and transcription work offline.
  >
  > Free: recordings of up to 20 minutes each, decision and action pins, Markdown export, a ready-made summary prompt you can paste into the AI tool you choose, and a consent notice you can send to participants.
  >
  > Sotto Pro (one-time purchase): no time limit, search across all your saved meetings, and Word (.docx) and subtitle (.srt) export.
  >
  > Sotto doesn't notify other participants. Tell everyone in the meeting that you are recording, and get any consent the law requires where you and they are.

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

  > Sotto is a WinUI 3 desktop app packaged with MSIX. runFullTrust is the standard capability for packaged desktop apps; Sotto uses it to capture the PC's audio output (WASAPI loopback) alongside the microphone while the user records. Its only network use is the one-time download of speech model files. Audio and transcripts stay on the PC.

- *Notes for certification*:

  > No account is needed. First select Download on the Speech model card to download the selected speech model (Balanced, 142 MB, by default), so an internet connection is needed once. Then select Start recording; a dialog explains that QuietLog captures the microphone and system audio, and Continue starts recording. Play any audio or speak for 30 seconds, then select Stop and transcribe; the transcript appears and the meeting is saved under Your meetings. Free recordings stop automatically at 20 minutes. Get Pro opens the Microsoft Store purchase dialog for the Sotto Pro durable add-on, which removes the limit and enables vault search and .docx/.srt export. The "Hide Sotto in supported screen sharing" switch is off by default; it only excludes Sotto's own window from screen capture.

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
| Reserved name(s) | `QuietLog: Offline Meeting Notes` (2026-12-03). `Sotto: Private Meeting Notes`: **not reserved yet** (renamed 2026-12-04) |
| Package/Identity/Name | `PreetamShenoy.QuietLogOfflineMeetingNotes` |
| Package/Identity/Publisher | `CN=9EB9AD0D-A7E1-41FE-9350-58CBA5BDD1DC` (PublisherDisplayName `Preetam Shenoy`) |
| App Store ID / Package Family Name | `9MXBR716LQJP` / `PreetamShenoy.QuietLogOfflineMeetingNotes_2rp36cd9831vm` |
| Pro add-on Store ID / content type chosen | `9NDN6R05SQR6` / *Electronic software download* |
| Privacy policy URL / support URL | |
| Commit packaged | `d2c8d4f` plus the uncommitted Sotto rename (2026-12-04) |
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
| 2026-12-03 | Claude, on the publisher's request | Committed the reviewed fixes and procedure updates | Commit `ccbeb70` on `feat/quietlog-v1.1`. Not pushed. Working tree clean afterwards. |
| 2026-12-03 | Claude | Section 5: set `Identity/Name` to `PreetamShenoy.QuietLogOfflineMeetingNotes` and `Identity/Publisher` to `CN=9EB9AD0D-A7E1-41FE-9350-58CBA5BDD1DC`, based on `ccbeb70` | Placeholder check prints nothing. `DisplayName`, `PublisherDisplayName` and `Version` (`1.0.0.0`) unchanged. Manifest edit not committed. |
| 2026-12-03 | Claude | Built one x64 test package without a Pro Store ID, in a temporary folder | Build passed with only the expected `mspdbcmf.exe` warning, 47.8 MB. The package reads `PreetamShenoy.QuietLogOfflineMeetingNotes`, `CN=9EB9AD0D-A7E1-41FE-9350-58CBA5BDD1DC`, `1.0.0.0`, x64, `QuietLog: Offline Meeting Notes`, `Preetam Shenoy`. Not uploadable: it has no add-on Store ID, so *Unlock Pro* is hidden. |
| 2026-12-03 | Claude, on the publisher's yes in chat | Section 4 step 3: created the add-on (*Durable*, product ID `quietlog_pro`) | Store ID `9NDN6R05SQR6`. |
| 2026-12-03 | Claude | Section 4 step 3: filled the add-on's Submission 1 as a draft (saved, not submitted) | *Properties*: lifetime *Forever*, content type *Electronic software download*. The privacy question ("Does this product access, collect, or transmit personal information?") is left unanswered: the truthful answer is *Yes* (QuietLog records audio), which needs the privacy policy URL from section 4 step 4. *Pricing and availability*: base price USD 2.99 (USD - United States), all 240 markets, public, displayed in the app's listing, release as soon as possible; shows *Complete*. *Store listings*: English (United States), name `QuietLog Pro`, the section 4 description (the field allows 200 characters); shows *Complete*. No 300 × 300 add-on icon uploaded (optional). *Age ratings* and *Submission options* untouched. |
| 2026-12-03 | Claude, on the publisher's yes in chat | Section 4 step 4: drafted [docs/site](docs/site) `privacy.html`, `support.html` and a short `index.html` (for the *Website* field), in the style of the NeuroOrbit site | Facts checked against the code: capture of the default microphone and default output, the consent dialog before every recording, temporary audio deleted after the transcript is saved, what the vault stores, the Hugging Face model download (no audio or transcripts sent), Microsoft Store license and purchase, clipboard and export, 20-minute limit with a warning at 19. Support email `pete.studioz.ai@gmail.com`, from `..\IQ-Enhancer\STORE.md`. Effective date December 3, 2026: change it to the publishing date. **Check in the section 7 smoke test before publishing:** (1) the vault, models and temporary audio really live in the package's private storage, because MSIX redirects `%LOCALAPPDATA%` writes from packaged desktop apps (expected under `%LOCALAPPDATA%\Packages\PreetamShenoy.QuietLogOfflineMeetingNotes_2rp36cd9831vm\LocalCache\Local\QuietLog`, not the section 3 path); (2) *Reset* in Windows Settings and uninstalling remove them, as both pages say. Pro on a second PC can only be checked after release (section 9 step 5). Not published, not committed. |
| 2026-12-03 | Claude, on the publisher's yes in chat | Section 6: tests, then built both Store packages with `QuietLogProStoreId=9NDN6R05SQR6` from `ccbeb70` plus the uncommitted manifest change | Tests 40 of 40 passed. x64 built in 68 s and ARM64 in 64 s, each with only the expected `mspdbcmf.exe` warning. The check shows `QuietLog_1.0.0.0_x64.msix` 47.8 MB and `QuietLog_1.0.0.0_arm64.msix` 46.2 MB, both `PreetamShenoy.QuietLogOfflineMeetingNotes`, `CN=9EB9AD0D-A7E1-41FE-9350-58CBA5BDD1DC`, `1.0.0.0`, `QuietLog: Offline Meeting Notes`, `ProIdInside : True`. Not uploaded. |
| 2026-12-03 | Claude, on the publisher's yes in chat (publisher approved the admin prompt) | Section 7 step 1: Windows App Certification Kit 10.0.26100.7705 on `QuietLog_1.0.0.0_x64.msix`, report in `QuietLog\AppPackages\Store\wack-report-x64.xml` | `Overall: PASS`, `Partial run: FALSE`. 23 tests passed. One **optional** test failed: *Package sanity test > Blocked executables*. It lists references to `CreateProcessW` / `ShellExecute*` and strings such as "cmd", "reg" and "MSBuild" inside the bundled .NET runtime and Windows App SDK files (`coreclr.dll`, `System.Private.CoreLib.dll`, `Microsoft.WindowsAppRuntime.Bootstrap.dll` and others) and the `QuietLog.exe` launcher. QuietLog's own code starts no other programs. This optional test concerns Windows in S mode and does not stop the overall PASS. The kit installed and removed the package itself; QuietLog is not left installed. ARM64 not tested. |
| 2026-12-03 | Claude, on the publisher's yes in chat | Section 7 step 2: installed the x64 package for the smoke test | The section 7 command failed with `0x80073CF0` ("Opening file from location: AppxManifest.xml failed"): Claude runs inside the packaged Claude desktop app, so files it writes under `%LOCALAPPDATA%` are redirected where the Windows installer cannot see them. Extracted to `QuietLog\AppPackages\LocalTest\x64` (ignored by git, and not deleted by a section 6 rebuild) instead, and `Add-AppxPackage -Register` worked: `PreetamShenoy.QuietLogOfflineMeetingNotes` 1.0.0.0 x64, Package Family Name `PreetamShenoy.QuietLogOfflineMeetingNotes_2rp36cd9831vm`, development mode. Don't delete that folder while this copy is installed. |
| 2026-12-03 | Claude with the publisher | Section 7 step 2: smoke test of the installed x64 package, first attempt | **Failed: recording does not start.** *Start Recording* > *Continue* downloaded the Balanced model (141.1 MB, about 75 s), then the status line read "Audio error: Access is denied. (0x80070005 (E_ACCESSDENIED))". Windows' microphone consent store has `Deny` for `PreetamShenoy.QuietLogOfflineMeetingNotes_2rp36cd9831vm`, while microphone access and desktop-app access are `Allow`. The app does not ask Windows for microphone permission before it starts capture and shows the raw error when it is refused. The failed start leaves `Sessions\20261203_070801_0877925` with two 46-byte (header-only) WAV files. **Layout is truncated** at the default window size: the top row sits in a horizontal scroller whose scroll bar covers the buttons, and the model picker and the *Hidden on Share* switch are cut off; the status text shares a row with the four export buttons and is cut to "Downloading the Ba". The download shows text only, no progress amount. Confirmed: app data is in the package's private storage (section 3 updated). These need code changes (rule 3): described to the publisher, not made. |
| 2026-12-03 | Claude, on the publisher's yes in chat | Code fixes for the smoke-test failures (exception to rule 3, approved in chat) | New `QuietLog/Services/MicrophoneAccessService.cs`: after the consent dialog and before the model download, QuietLog asks Windows for microphone access (`MediaCapture.InitializeAsync`, audio only), which shows Windows' own prompt the first time. If access is off it shows "Microphone access is off" with *Open Settings* (`ms-settings:privacy-microphone`); with no microphone it says so; an access-denied error from capture itself gets the same handling. `AudioCaptureService` deletes the new session folder when capture fails to start. The model download reports progress ("... 50 MB of about 142 MB"). Layout: new `QuietLog/Controls/WrapPanel.cs`; the recording controls, model picker and *Hidden on Share* wrap instead of scrolling sideways, the status text has its own row, the export buttons wrap, and the window opens at 1200 × 800 (scaled for the display, centred, limited to the work area) with a 720 × 520 minimum. 6 new strings in all six languages. Tests 40 of 40 passed; x64 build 0 warnings. Not committed. |
| 2026-12-03 | Claude | Uninstalled the first test copy, rebuilt both Store packages (section 6) and reinstalled x64 | Uninstalling removed the app's data folder (`%LOCALAPPDATA%\Packages\PreetamShenoy.QuietLogOfflineMeetingNotes_2rp36cd9831vm`) and its microphone consent entry, which confirms the privacy policy's uninstall claim (*Reset* not yet checked). Rebuilt packages: x64 47.8 MB, arm64 46.2 MB, same identity, `1.0.0.0`, `ProIdInside=True`. Window opened at 1800 × 1128 physical pixels on this 150% display; every control is inside the window. |
| 2026-12-03 | Claude with the publisher | Section 7 step 2: smoke test, second attempt | Microphone consent is now `Allow`. The Balanced model downloaded with MB progress shown. Recording ran (the `Me` track grew to 882,122 bytes in about 27 s), transcription finished, and the meeting was saved with 5 segments, all labelled Me. **The Remote (system audio) track received no audio** and was dropped: to be checked whether audio was playing during the test. Still to check: *Cancel* in the consent dialog, offline recording, *Export .md*, *Copy AI Prompt*, *Unlock Pro*. |
| 2026-12-03 | Claude, on the publisher's yes in chat | Redesigned the main window (exception to rule 3, approved in chat after a mockup) | The publisher asked why *Start Recording* worked before the model was downloaded (one click ran consent, microphone check, download, then started recording by itself when the download ended) and found the UI too plain. New layout: sidebar with *New recording*, search, meetings with date and length, and a *QuietLog Pro* card with *Get Pro*; a *Speech model* card that shows whether the chosen model is on the PC, with *Download*, a progress bar and *Cancel* (a cancelled or failed download leaves no partial file); *Start recording* is greyed out until the model is ready and never starts by itself; while recording, a timer, *Me* and *Remote* level bars, *Pin decision*, *Pin action*, *Stop and transcribe* and the pins so far; a meeting view with speaker rows, pins in the transcript, a *Highlights* tab, *Copy AI prompt* and an *Export* menu. 16 new code strings and 21 new XAML strings in all six languages; 9 old XAML strings removed. New test for the level meter: 41 of 41 pass. Store description, reviewer notes, the section 7 checklist and the drafted support and privacy pages updated to the new button names and flow. |
| 2026-12-03 | Claude, on the publisher's request | Committed everything | `5acc98c` manifest identity and procedure, `f9e3f7b` drafted site pages, `54c64fc` redesign with the earlier microphone and layout fixes, on `feat/quietlog-v1.1`. Not pushed. |
| 2026-12-03 | Claude, with the publisher using the app at the same time | Section 6 and section 7 step 2: rebuilt both packages from `54c64fc`, reinstalled x64 over the test copy (data kept), smoke test of the new window | x64 87 s and ARM64 builds, only the `mspdbcmf.exe` warning; both 1.0.0.0 with the Partner Center identity and `ProIdInside=True` (x64 47.8 MB, ARM64 46.3 MB). The Balanced model was found and shown as ready. Choosing Fast showed "Not downloaded yet · about 75 MB" with *Start recording* greyed out; *Download* showed 17 MB of 75 MB after 6 s; *Cancel* said "Download cancelled." and left only `ggml-base.bin` in `Models`. The saved meeting opened with speaker rows and tabs. Two recordings were started and saved (meetings 13:14 and 13:16, *Me* lines only). The app window disappeared once with no entry in the Windows event log, most likely closed by hand during the shared session; it did not recur. The text-to-speech clip meant for the *Remote* check played only after the recording had stopped, so **system audio capture is still unchecked**. |
| 2026-12-04 | Claude, on the publisher's request | Section 6: tests, then rebuilt both packages from `d2c8d4f` | Tests 64 of 64 passed. x64 built in 32 s and ARM64 in 25 s, each with only the `mspdbcmf.exe` warning. Both `PreetamShenoy.QuietLogOfflineMeetingNotes`, `CN=9EB9AD0D-A7E1-41FE-9350-58CBA5BDD1DC`, `1.0.0.0`, `ProIdInside : True`; x64 49.4 MB, ARM64 47.8 MB, about 1.5 MB larger because `d2c8d4f` adds the Whisper.net NoAvx runtime. Both packages carry native Whisper files for every architecture (x64, x86, ARM64, plus Linux `.so` files from the NoAvx package); the x86 and ARM64 files were already in the x64 package when the kit passed on 2026-12-03. Superseded by the rename build below. |
| 2026-12-04 | Claude, on the publisher's choice in chat (exception to rule 3) | Renamed the product from QuietLog to `Sotto: Private Meeting Notes` | Changed user-facing text only: manifest `DisplayName` and Start menu name (`Sotto`), the window title and labels in `MainWindow.xaml`, every app string that named the product in all six languages (`AppStrings*.resx`, `Resources.resw`), the default export file name (`Sotto-Meeting`), two error messages, and the three [docs/site](docs/site) drafts. Kept the internal names listed in section 3. The app logos have no text and are unchanged. Tests 64 of 64 passed. Rebuilt both packages: same identity, `1.0.0.0`, `Sotto: Private Meeting Notes`, Start menu `Sotto`, `ProIdInside : True`, x64 49.4 MB, ARM64 47.8 MB. **The new name is not reserved in Partner Center yet.** Not committed. |
| 2026-12-04 | Claude, on the publisher's yes in chat (publisher approved the admin prompt) | Uninstalled the test copy, then section 7 step 1: Windows App Certification Kit 10.0.26100.7705 on the Sotto `QuietLog_1.0.0.0_x64.msix`, report in `QuietLog\AppPackages\Store\wack-report-x64.xml` | Uninstalling removed the app data folder (Balanced model and test meetings). Kit: `Overall: PASS`, `Partial run: FALSE`, in about 5 minutes. 23 of 24 tests passed, including *Platform appropriate files*, so the Whisper files for other architectures are accepted. The one failure is the **optional** *Blocked executables* test, the same as on 2026-12-03: it names process-launch references and strings such as "cmd" in the bundled .NET runtime and Windows App SDK files and in the `QuietLog.exe` launcher, and none of the Whisper files. The kit removed the package afterwards; nothing is left installed. |

## Known gaps to decide before submitting

These came up while writing this procedure. They are the publisher's call, and none blocks the upload by itself:

- The app still needs a clean signed-package smoke test after the Partner Center identity and add-on Store ID are configured.
- No recording recovery after an app restart, and no automatic switch when the audio device changes (from `PROGRESS.md`).
- There is no way to delete a single meeting from the vault. The privacy policy says so and points to *Reset* or uninstalling, which remove everything.
