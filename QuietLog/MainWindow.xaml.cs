using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using QuietLog.Core.Models;
using QuietLog.Core.Policies;
using QuietLog.Core.Services;
using QuietLog.Core.Utilities;
using QuietLog.Interop;
using QuietLog.Services;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage.Pickers;

namespace QuietLog;

public sealed partial class MainWindow : Window
{
    private readonly AudioCaptureService _audio = new();
    private readonly WhisperTranscriptionService _whisper = new();
    private readonly VaultDatabaseService _vault = new();
    private readonly StoreLicenseService _license = new();
    private readonly GlobalHotkeyManager _hotkeys;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly SemaphoreSlim _stopLock = new(1, 1);

    private bool _isPro;
    private string? _activeSessionDir;
    private DateTime _sessionStartUtc;
    private string _activeTitle = "Untitled Meeting";
    private string _recordingTitle = "Untitled Meeting";
    private List<TranscriptSegment> _currentSegments = new();
    private readonly List<TranscriptSegment> _livePins = new();

    public MainWindow()
    {
        InitializeComponent();
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        WindowPrivacyHelper.SetHiddenFromScreenShare(hwnd, hidden: true);

        _hotkeys = new GlobalHotkeyManager(hwnd);
        _hotkeys.HotkeyPressed += OnGlobalHotkey;

        _timer.Tick += Timer_Tick;
        Closed += (_, _) => { _timer.Stop(); _hotkeys.Dispose(); _audio.Dispose(); _stopLock.Dispose(); };

        _ = InitializeStateAsync();
    }

    private async Task InitializeStateAsync()
    {
        try
        {
            _isPro = await _license.IsProUnlockedAsync();
            if (_isPro) UnlockProButton.Visibility = Visibility.Collapsed;
            RefreshVaultList();
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Startup warning: {ex.Message}";
        }
    }

    private void OnGlobalHotkey(int hotkeyId)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            if (hotkeyId == GlobalHotkeyManager.HotkeyToggleRecord) RecordButton_Click(this, new RoutedEventArgs());
            else if (hotkeyId == GlobalHotkeyManager.HotkeyPinDecision) AddLivePin("Decision");
            else if (hotkeyId == GlobalHotkeyManager.HotkeyPinAction) AddLivePin("Action");
        });
    }

    private void Timer_Tick(object? sender, object e)
    {
        var elapsed = DateTime.UtcNow - _sessionStartUtc;
        if (FreeTierPolicy.ShouldShowLimitWarning(_isPro, elapsed))
        {
            StatusText.Text = $"Recording · {elapsed:mm\\:ss} · Free 20:00 cap approaching (Unlock Pro for unlimited)";
        }
        else
        {
            StatusText.Text = $"Recording · {elapsed:mm\\:ss} · Mic + System Audio (Offline)";
        }

        if (FreeTierPolicy.ShouldStopRecording(_isPro, elapsed))
        {
            StatusText.Text = "20:00 Free Limit Reached — Stopping & Saving Locally...";
            _ = StopAndTranscribeAsync();
        }
    }

    private async void RecordButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!_audio.IsRecording)
            {
                _livePins.Clear();
                _sessionStartUtc = DateTime.UtcNow;
                _recordingTitle = $"Meeting {_sessionStartUtc.ToLocalTime():yyyy-MM-dd HH:mm}";
                _activeTitle = _recordingTitle;
                var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                _activeSessionDir = Path.Combine(appData, "QuietLog", "Sessions", _sessionStartUtc.ToString("yyyyMMdd_HHmmss"));

                _audio.StartSession(_activeSessionDir);
                _timer.Start();
                RecordButton.Content = "Stop & Transcribe (Ctrl+Shift+R)";
                StatusText.Text = "Recording · 00:00 · 100% Offline";
                return;
            }

            await StopAndTranscribeAsync();
        }
        catch (Exception ex)
        {
            RecordButton.IsEnabled = true;
            StatusText.Text = $"Audio error: {ex.Message}";
        }
    }

    private async Task StopAndTranscribeAsync()
    {
        if (!await _stopLock.WaitAsync(0)) return;
        try
        {
            if (!_audio.IsRecording) return;
            _timer.Stop();
            RecordButton.IsEnabled = false;
            StatusText.Text = "Preparing local Whisper engine...";

            var sessionDir = _activeSessionDir!;
            var recordingTitle = _recordingTitle;
            var (remote16k, me16k) = await Task.Run(() => _audio.StopAndResample(sessionDir));
            var durationSec = (int)(DateTime.UtcNow - _sessionStartUtc).TotalSeconds;

            var profile = ModelPicker.SelectedIndex switch
            {
                0 => LocalModelProfile.FastTiny,
                2 => LocalModelProfile.AccurateSmall,
                _ => LocalModelProfile.BalancedBase
            };

            var progress = new Progress<string>(msg => StatusText.Text = msg);
            var modelPath = await _whisper.EnsureModelAsync(profile, progress);

            StatusText.Text = "Transcribing locally on your PC...";
            var remoteSegs = remote16k != null
                ? await _whisper.TranscribeWavAsync(remote16k, "Remote", modelPath)
                : new List<TranscriptSegment>();
            var meSegs = me16k != null
                ? await _whisper.TranscribeWavAsync(me16k, "Me", modelPath)
                : new List<TranscriptSegment>();

            _activeTitle = recordingTitle;
            _currentSegments = FreeTierPolicy.MergeChronologically(_livePins, remoteSegs, meSegs);
            _vault.SaveMeeting(_activeTitle, durationSec, _currentSegments);
            TranscriptBox.Text = ExportService.BuildMarkdown(_activeTitle, _currentSegments);
            RefreshVaultList();

            StatusText.Text = $"Saved locally ({_currentSegments.Count} segments · Zero cloud upload)";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Transcription failed: {ex.Message}";
        }
        finally
        {
            RecordButton.Content = "Start Recording (Ctrl+Shift+R)";
            RecordButton.IsEnabled = true;
            _stopLock.Release();
        }
    }

    private void AddLivePin(string tag)
    {
        var elapsed = _audio.IsRecording ? DateTime.UtcNow - _sessionStartUtc : TimeSpan.Zero;
        _livePins.Add(new TranscriptSegment(elapsed, elapsed, "Pin", $"Marked {tag} at {elapsed:mm\\:ss}", tag));
        StatusText.Text = $"Pinned [{tag}] at {elapsed:mm\\:ss}";
    }

    private void PinDecision_Click(object sender, RoutedEventArgs e) => AddLivePin("Decision");
    private void PinAction_Click(object sender, RoutedEventArgs e) => AddLivePin("Action");

    private void Consent_Click(object sender, RoutedEventArgs e)
    {
        StatusText.Text = TryCopyToClipboard("Note: I'm recording local offline notes on my PC for personal reference (no bot, no cloud upload). Let me know if you prefer I pause.")
            ? "Consent notice copied to clipboard"
            : "Clipboard busy — please try copying again";
    }

    private void HideFromShareToggle_Toggled(object sender, RoutedEventArgs e)
    {
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        WindowPrivacyHelper.SetHiddenFromScreenShare(hwnd, HideFromShareToggle.IsOn);
    }

    private void RefreshVaultList(string? query = null)
        => MeetingsList.ItemsSource = _vault.ListRecentMeetings(query);

    private void VaultSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!FreeTierPolicy.CanUseVaultSearch(_isPro) && !string.IsNullOrWhiteSpace(VaultSearchBox.Text))
        {
            StatusText.Text = "Cross-meeting vault search is a QuietLog Pro ($2.99 once) feature.";
            return;
        }
        RefreshVaultList(VaultSearchBox.Text);
    }

    private void MeetingsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (MeetingsList.SelectedItem is not MeetingSummary item) return;
        _activeTitle = item.Title;
        _currentSegments = _vault.GetMeetingSegments(item.Id);
        TranscriptBox.Text = ExportService.BuildMarkdown(_activeTitle, _currentSegments);
    }

    private async void ExportMd_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_currentSegments.Count == 0) { StatusText.Text = "Nothing to export yet."; return; }
            var path = await PickSavePathAsync(".md", "Markdown");
            if (path == null) return;
            await File.WriteAllTextAsync(path, ExportService.BuildMarkdown(_activeTitle, _currentSegments));
            StatusText.Text = "Exported Markdown locally";
        }
        catch (Exception ex) { StatusText.Text = $"Export failed: {ex.Message}"; }
    }

    private async void ExportDocx_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!FreeTierPolicy.CanExportDocxOrSrt(_isPro)) { StatusText.Text = "Word (.docx) export requires QuietLog Pro ($2.99 once)."; return; }
            if (_currentSegments.Count == 0) { StatusText.Text = "Nothing to export yet."; return; }
            var path = await PickSavePathAsync(".docx", "Word Document");
            if (path == null) return;
            ExportService.WriteDocx(path, _activeTitle, _currentSegments);
            StatusText.Text = "Exported Word (.docx) locally";
        }
        catch (Exception ex) { StatusText.Text = $"Export failed: {ex.Message}"; }
    }

    private async void ExportSrt_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (!FreeTierPolicy.CanExportDocxOrSrt(_isPro)) { StatusText.Text = "Subtitle (.srt) export requires QuietLog Pro ($2.99 once)."; return; }
            if (_currentSegments.Count == 0) { StatusText.Text = "Nothing to export yet."; return; }
            var path = await PickSavePathAsync(".srt", "SubRip Subtitles");
            if (path == null) return;
            await File.WriteAllTextAsync(path, ExportService.BuildSrt(_currentSegments));
            StatusText.Text = "Exported .srt subtitles locally";
        }
        catch (Exception ex) { StatusText.Text = $"Export failed: {ex.Message}"; }
    }

    private void CopyPrompt_Click(object sender, RoutedEventArgs e)
    {
        if (_currentSegments.Count == 0) { StatusText.Text = "Nothing to copy yet."; return; }
        StatusText.Text = TryCopyToClipboard(ExportService.BuildLlmSummaryPrompt(_activeTitle, _currentSegments))
            ? "Copied summary prompt + transcript to clipboard"
            : "Clipboard busy — please try copying again";
    }

    private async void UnlockProButton_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
            if (await _license.PurchaseProAsync(hwnd))
            {
                _isPro = true;
                UnlockProButton.Visibility = Visibility.Collapsed;
                StatusText.Text = "QuietLog Pro unlocked — thank you!";
            }
        }
        catch (Exception ex) { StatusText.Text = $"Purchase error: {ex.Message}"; }
    }

    private async Task<string?> PickSavePathAsync(string ext, string label)
    {
        var picker = new FileSavePicker { SuggestedFileName = FilenameSanitizer.Sanitize(_activeTitle) };
        picker.FileTypeChoices.Add(label, new List<string> { ext });
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WinRT.Interop.WindowNative.GetWindowHandle(this));
        var file = await picker.PickSaveFileAsync();
        return file?.Path;
    }

    private static bool TryCopyToClipboard(string text)
    {
        try
        {
            var pkg = new DataPackage();
            pkg.SetText(text);
            Clipboard.SetContent(pkg);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
