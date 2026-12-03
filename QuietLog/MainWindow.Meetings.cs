using System.Collections.ObjectModel;
using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using QuietLog.Core.Models;
using QuietLog.Core.Policies;
using QuietLog.Core.Resources;
using QuietLog.Core.Services;
using QuietLog.Core.Utilities;
using QuietLog.ViewModels;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage.Pickers;

namespace QuietLog;

public sealed partial class MainWindow
{
    private const int VaultPageSize = 50;
    private readonly ObservableCollection<MeetingListItem> _vaultItems = [];
    private CancellationTokenSource? _vaultRefresh;
    private bool _suppressMeetingSelection;
    private bool _showingSearchLanding;
    private int _meetingLoadVersion;
    private MeetingSummary? _activeMeeting;
    private IReadOnlyList<TranscriptSegment> _currentSegments = [];
    private IReadOnlyList<TranscriptRow> _transcriptRows = [];
    private TranscriptRow? _selectedTranscriptRow;

    private void NewRecordingButton_Click(object sender, RoutedEventArgs e) => ShowRecordPanel();

    private void ShowRecordPanel()
    {
        _meetingLoadVersion++;
        _activeMeeting = null;
        _showingSearchLanding = false;
        _suppressMeetingSelection = true;
        MeetingsList.SelectedItem = null;
        _suppressMeetingSelection = false;
        MeetingPanel.Visibility = Visibility.Collapsed;
        RecordPanel.Visibility = Visibility.Visible;
    }

    private async Task RefreshVaultListAsync(bool append = false, bool debounce = false, long? selectId = null)
    {
        if (_vault is not { } vault || _lifetime.IsCancellationRequested) return;
        _vaultRefresh?.Cancel();
        using var request = new CancellationTokenSource();
        _vaultRefresh = request;
        var query = FreeTierPolicy.CanUseVaultSearch(_isPro) ? VaultSearchBox.Text.Trim() : string.Empty;
        var offset = append ? _vaultItems.Count : 0;
        var hasQuery = query.Length != 0;
        VaultMoreButton.Visibility = Visibility.Collapsed;
        try
        {
            if (debounce) await Task.Delay(200, request.Token);
            var page = await Task.Run(() => hasQuery
                ? vault.SearchMeetings(query, VaultPageSize + 1, offset).Select(match => new MeetingListItem(match.Summary, match)).ToList()
                : vault.ListRecentMeetings(limit: VaultPageSize + 1, offset: offset).Select(meeting => new MeetingListItem(meeting)).ToList(),
                request.Token);
            if (request.IsCancellationRequested || _lifetime.IsCancellationRequested) return;

            var keepId = selectId ?? _activeMeeting?.Id;
            _suppressMeetingSelection = true;
            if (!append) _vaultItems.Clear();
            foreach (var item in page.Take(VaultPageSize))
                _vaultItems.Add(item);
            var selected = _vaultItems.FirstOrDefault(item => item.Summary.Id == keepId);
            MeetingsList.SelectedItem = selected;
            _suppressMeetingSelection = false;

            MeetingsEmptyText.Text = hasQuery ? AppStrings.Get("VaultNoResults") : AppStrings.Get("VaultEmpty");
            MeetingsEmptyText.Visibility = When(_vaultItems.Count == 0 && !hasQuery);
            VaultMoreButton.Visibility = When(page.Count > VaultPageSize);

            if (hasQuery && selected == null)
                ShowSearchLanding();
            else if (!hasQuery && _showingSearchLanding)
                ShowRecordPanel();
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (!request.IsCancellationRequested && !_lifetime.IsCancellationRequested)
                StatusText.Text = AppStrings.Format("VaultOperationFailedFormat", ex.Message);
        }
        finally
        {
            if (_vaultRefresh == request) _vaultRefresh = null;
        }
    }

    private async void VaultSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_ready && FreeTierPolicy.CanUseVaultSearch(_isPro))
            await RefreshVaultListAsync(debounce: true);
    }

    private async void VaultMore_Click(object sender, RoutedEventArgs e) => await RefreshVaultListAsync(append: true);

    private async void MeetingsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_suppressMeetingSelection && MeetingsList.SelectedItem is MeetingListItem item)
            await ShowMeetingAsync(item.Summary, item.Match?.SegmentId);
    }

    private void ShowSearchLanding()
    {
        _meetingLoadVersion++;
        _activeMeeting = null;
        _showingSearchLanding = true;
        MeetingTitleText.Text = AppStrings.Get("VaultSearchPlaceholder");
        MeetingMetaText.Text = string.Empty;
        MeetingTabs.Visibility = Visibility.Collapsed;
        TranscriptSearchPanel.Visibility = Visibility.Collapsed;
        TranscriptSearchStatus.Visibility = Visibility.Collapsed;
        MeetingWarningText.Visibility = Visibility.Collapsed;
        TranscriptList.Visibility = Visibility.Collapsed;
        HighlightsList.Visibility = Visibility.Collapsed;
        ExportButton.Visibility = Visibility.Collapsed;
        MeetingMenuButton.Visibility = Visibility.Collapsed;
        SetMeetingEmpty(AppStrings.Get(_vaultItems.Count == 0 ? "VaultNoResults" : "VaultChooseResult"));
        RecordPanel.Visibility = Visibility.Collapsed;
        MeetingPanel.Visibility = Visibility.Visible;
    }

    private async Task ShowMeetingAsync(MeetingSummary meeting, long? focusSegmentId = null, bool openTranscript = false)
    {
        if (_vault is not { } vault || _lifetime.IsCancellationRequested) return;
        var version = ++_meetingLoadVersion;
        _showingSearchLanding = false;
        _activeMeeting = null;
        _currentSegments = [];
        _transcriptRows = [];
        _selectedTranscriptRow = null;
        TranscriptList.ItemsSource = _transcriptRows;
        HighlightsList.ItemsSource = null;
        TranscriptSearchBox.Text = string.Empty;
        MeetingTitleText.Text = meeting.Title;
        MeetingMetaText.Text = meeting.CreatedLocal;
        MeetingWarningText.Visibility = Visibility.Collapsed;
        MeetingTabs.Visibility = Visibility.Collapsed;
        TranscriptSearchPanel.Visibility = Visibility.Collapsed;
        TranscriptSearchStatus.Visibility = Visibility.Collapsed;
        TranscriptList.Visibility = Visibility.Collapsed;
        HighlightsList.Visibility = Visibility.Collapsed;
        MeetingEmptyText.Text = AppStrings.Get("MeetingOpening");
        MeetingEmptyText.Visibility = Visibility.Visible;
        ExportButton.IsEnabled = false;
        MeetingMenuButton.IsEnabled = false;
        ExportButton.Visibility = Visibility.Visible;
        MeetingMenuButton.Visibility = Visibility.Visible;
        RecordPanel.Visibility = Visibility.Collapsed;
        MeetingPanel.Visibility = Visibility.Visible;
        try
        {
            var segments = await Task.Run(() => vault.GetMeetingSegments(meeting.Id));
            if (_lifetime.IsCancellationRequested || version != _meetingLoadVersion) return;

            _activeMeeting = meeting;
            _currentSegments = segments;
            var speech = segments.Where(segment => segment.PinKind == TranscriptPin.None).ToArray();
            _transcriptRows = [.. segments.Select(segment => TranscriptRow.From(segment,
                segment.PinKind == TranscriptPin.None ? null : FindEvidence(speech, segment.Start)))];
            var highlights = _transcriptRows.Where(row => row.IsPin).ToArray();
            MeetingTitleText.Text = meeting.Title;
            MeetingMetaText.Text = string.Join(" · ", meeting.CreatedLocal, MeetingListItem.FormatDuration(meeting.DurationSeconds),
                MeetingListItem.FormatPinCount(highlights.Length));
            MeetingWarningText.Text = DescribeCaptureWarnings(meeting.CaptureWarnings);
            MeetingWarningText.Visibility = When(MeetingWarningText.Text.Length > 0);
            HighlightsList.ItemsSource = highlights;
            HighlightsTab.Text = AppStrings.Get("MeetingBrief");
            MeetingTabs.Visibility = Visibility.Visible;
            ExportButton.IsEnabled = segments.Count > 0;
            MeetingMenuButton.IsEnabled = true;
            MeetingTabs.SelectedItem = openTranscript || focusSegmentId != null ? TranscriptTab : HighlightsTab;
            UpdateMeetingTab();
            if (focusSegmentId is { } id) JumpToTranscript(id);
        }
        catch (Exception ex)
        {
            if (_lifetime.IsCancellationRequested || version != _meetingLoadVersion) return;
            MeetingEmptyText.Text = AppStrings.Format("VaultOperationFailedFormat", ex.Message);
        }
    }

    private static TranscriptSegment? FindEvidence(TranscriptSegment[] speech, TimeSpan at)
    {
        var covering = speech.LastOrDefault(segment => segment.Start <= at && segment.End >= at);
        if (covering != null) return covering;
        var nearest = speech.MinBy(segment => segment.End < at ? at - segment.End : segment.Start - at);
        if (nearest == null) return null;
        var distance = nearest.End < at ? at - nearest.End : nearest.Start - at;
        return distance <= TimeSpan.FromSeconds(12) ? nearest : null;
    }

    private static string DescribeCaptureWarnings(CaptureWarnings warnings)
    {
        if (warnings == CaptureWarnings.None) return string.Empty;
        var messages = new List<string>();
        if (warnings.HasFlag(CaptureWarnings.Interrupted)) messages.Add(AppStrings.Get("MeetingInterrupted"));
        if (warnings.HasFlag(CaptureWarnings.NoSpeech)) messages.Add(AppStrings.MeetingNoSpeech);
        else
        {
            if (warnings.HasFlag(CaptureWarnings.RemoteMissing)) messages.Add(AppStrings.Get("MeetingMissingRemote"));
            if (warnings.HasFlag(CaptureWarnings.MicrophoneMissing)) messages.Add(AppStrings.Get("MeetingMissingMicrophone"));
        }
        return string.Join(" ", messages);
    }

    private void MeetingTabs_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        if (_ready) UpdateMeetingTab();
    }

    private void UpdateMeetingTab()
    {
        if (_activeMeeting == null) return;
        var brief = MeetingTabs.SelectedItem == HighlightsTab;
        TranscriptList.Visibility = When(!brief);
        TranscriptSearchPanel.Visibility = When(!brief);
        HighlightsList.Visibility = When(brief);
        if (brief)
        {
            SetMeetingEmpty(_transcriptRows.Any(row => row.IsPin) ? null : AppStrings.Get("MeetingBriefEmpty"));
            return;
        }
        UpdateTranscriptFilter();
    }

    private void SetMeetingEmpty(string? message)
    {
        MeetingEmptyText.Text = message ?? string.Empty;
        MeetingEmptyText.Visibility = When(message != null);
    }

    private void TranscriptSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_ready && _activeMeeting != null && MeetingTabs.SelectedItem == TranscriptTab)
            UpdateTranscriptFilter();
    }

    private void UpdateTranscriptFilter()
    {
        var query = TranscriptSearchBox.Text.Trim();
        var filtering = query.Length > 0;
        var compare = CultureInfo.CurrentCulture.CompareInfo;
        const CompareOptions options = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
        var rows = !filtering ? _transcriptRows : _transcriptRows.Where(row =>
            compare.IndexOf(row.IsPin ? row.PinLabel : row.Text, query, options) >= 0 ||
            compare.IndexOf(row.Speaker, query, options) >= 0).ToArray();

        var selected = _selectedTranscriptRow;
        TranscriptList.ItemsSource = rows;
        TranscriptList.SelectedItem = selected != null && rows.Contains(selected) ? selected : null;
        SetTranscriptSelection(TranscriptList.SelectedItem as TranscriptRow);
        TranscriptSearchStatus.Text = filtering && rows.Count > 0 ? AppStrings.Format("TranscriptResultsFormat", rows.Count) : string.Empty;
        TranscriptSearchStatus.Visibility = When(TranscriptSearchStatus.Text.Length > 0);
        SetMeetingEmpty(rows.Count == 0 && filtering ? AppStrings.Get("TranscriptNoResults")
            : rows.All(row => row.IsPin) && !filtering ? AppStrings.MeetingNoSpeech : null);
    }

    private void TranscriptList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is TranscriptRow row)
        {
            TranscriptList.SelectedItem = row;
            SetTranscriptSelection(row);
        }
    }

    private void TranscriptList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_ready) SetTranscriptSelection(TranscriptList.SelectedItem as TranscriptRow);
    }

    private void SetTranscriptSelection(TranscriptRow? row)
    {
        _selectedTranscriptRow = row;
        var hasSpeech = row is { IsPin: false };
        EditTranscriptButton.IsEnabled = hasSpeech;
        CopyExcerptButton.IsEnabled = hasSpeech;
    }

    private void HighlightsList_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is TranscriptRow row)
            JumpToTranscript(row.EvidenceSegmentId ?? row.SegmentId);
    }

    private void JumpToTranscript(long segmentId)
    {
        var row = _transcriptRows.FirstOrDefault(item => item.SegmentId == segmentId);
        if (row == null) return;
        TranscriptSearchBox.Text = string.Empty;
        MeetingTabs.SelectedItem = TranscriptTab;
        UpdateMeetingTab();
        TranscriptList.SelectedItem = row;
        SetTranscriptSelection(row);
        TranscriptList.ScrollIntoView(row, ScrollIntoViewAlignment.Leading);
    }

    private async void RenameMeeting_Click(object sender, RoutedEventArgs e)
    {
        if (_activeMeeting is not { } meeting || _vault is not { } vault) return;
        try
        {
            var title = await AskForTextAsync(AppStrings.Get("RenameMeetingTitle"), meeting.Title, multiline: false);
            if (title == null) return;
            if (await Task.Run(() => vault.RenameMeeting(meeting.Id, title)))
            {
                var updated = meeting with { Title = title };
                if (_activeMeeting?.Id == meeting.Id)
                {
                    _activeMeeting = updated;
                    MeetingTitleText.Text = title;
                }
                await RefreshVaultListAsync();
                StatusText.Text = AppStrings.Get("MeetingRenamed");
            }
        }
        catch (Exception ex) { StatusText.Text = AppStrings.Format("VaultOperationFailedFormat", ex.Message); }
    }

    private async void DeleteMeeting_Click(object sender, RoutedEventArgs e)
    {
        if (_activeMeeting is not { } meeting || _vault is not { } vault) return;
        try
        {
            if (!await ConfirmAsync(AppStrings.Get("DeleteMeetingTitle"), AppStrings.Format("DeleteMeetingBodyFormat", meeting.Title), AppStrings.Get("DeleteAction")))
                return;
            if (await Task.Run(() => vault.DeleteMeeting(meeting.Id)))
            {
                if (_activeMeeting?.Id == meeting.Id) ShowRecordPanel();
                await RefreshVaultListAsync();
                StatusText.Text = AppStrings.Get("MeetingDeleted");
            }
        }
        catch (Exception ex) { StatusText.Text = AppStrings.Format("VaultOperationFailedFormat", ex.Message); }
    }

    private async void EditTranscript_Click(object sender, RoutedEventArgs e)
    {
        if (_activeMeeting is not { } meeting || _vault is not { } vault ||
            _selectedTranscriptRow is not { IsPin: false } row || row.SegmentId == 0) return;
        try
        {
            var text = await AskForTextAsync(AppStrings.Get("EditTranscriptTitle"), row.Text, multiline: true);
            if (text == null) return;
            if (await Task.Run(() => vault.UpdateSegmentText(meeting.Id, row.SegmentId, text)))
            {
                if (_activeMeeting?.Id == meeting.Id) await ShowMeetingAsync(meeting, row.SegmentId, openTranscript: true);
                await RefreshVaultListAsync();
                StatusText.Text = AppStrings.Get("TranscriptLineSaved");
            }
        }
        catch (Exception ex) { StatusText.Text = AppStrings.Format("VaultOperationFailedFormat", ex.Message); }
    }

    private void CopyExcerpt_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedTranscriptRow is not { IsPin: false } row) return;
        StatusText.Text = TryCopyToClipboard($"[{row.Time}] {row.Speaker}: {row.Text}")
            ? AppStrings.Get("TranscriptExcerptCopied") : AppStrings.StatusClipboardBusy;
    }

    private async Task<string?> AskForTextAsync(string title, string currentText, bool multiline)
    {
        var input = new TextBox
        {
            Text = currentText,
            AcceptsReturn = multiline,
            TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
            MinHeight = multiline ? 100 : 0,
            MaxHeight = multiline ? 240 : double.PositiveInfinity,
            MaxLength = multiline ? 0 : 200
        };
        var dialog = new ContentDialog
        {
            XamlRoot = Content.XamlRoot,
            Title = title,
            Content = input,
            PrimaryButtonText = AppStrings.Get("SaveAction"),
            CloseButtonText = AppStrings.DialogCancel,
            DefaultButton = ContentDialogButton.Primary,
            IsPrimaryButtonEnabled = !string.IsNullOrWhiteSpace(currentText)
        };
        input.TextChanged += (_, _) => dialog.IsPrimaryButtonEnabled = !string.IsNullOrWhiteSpace(input.Text);
        dialog.Opened += (_, _) =>
        {
            input.Focus(FocusState.Programmatic);
            input.SelectAll();
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary ? input.Text.Trim() : null;
    }

    private async Task<bool> ConfirmAsync(string title, string body, string action)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = Content.XamlRoot,
            Title = title,
            Content = new TextBlock { Text = body, TextWrapping = TextWrapping.Wrap },
            PrimaryButtonText = action,
            CloseButtonText = AppStrings.DialogCancel,
            DefaultButton = ContentDialogButton.Close
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    private enum ExportFormat { Markdown, Word, Subtitles }

    private async void ExportMd_Click(object sender, RoutedEventArgs e) => await ExportMeetingAsync(ExportFormat.Markdown);
    private async void ExportDocx_Click(object sender, RoutedEventArgs e) => await ExportMeetingAsync(ExportFormat.Word);
    private async void ExportSrt_Click(object sender, RoutedEventArgs e) => await ExportMeetingAsync(ExportFormat.Subtitles);

    private async Task ExportMeetingAsync(ExportFormat format)
    {
        if (format != ExportFormat.Markdown && !FreeTierPolicy.CanExportDocxOrSrt(_isPro))
        {
            StatusText.Text = format == ExportFormat.Word ? AppStrings.StatusDocxProRequired : AppStrings.StatusSrtProRequired;
            return;
        }
        if (_activeMeeting is not { } meeting || _currentSegments.Count == 0 ||
            (format == ExportFormat.Subtitles && _currentSegments.All(segment => segment.PinKind != TranscriptPin.None)))
        {
            StatusText.Text = AppStrings.StatusNothingToExport;
            return;
        }

        var segments = _currentSegments.ToArray();
        var (extension, fileType, status) = format switch
        {
            ExportFormat.Word => (".docx", AppStrings.FileTypeWordDocument, AppStrings.StatusExportedDocx),
            ExportFormat.Subtitles => (".srt", AppStrings.FileTypeSubRip, AppStrings.StatusExportedSrt),
            _ => (".md", AppStrings.FileTypeMarkdown, AppStrings.StatusExportedMd)
        };

        try
        {
            var path = await PickSavePathAsync(meeting.Title, extension, fileType);
            if (path == null) return;
            switch (format)
            {
                case ExportFormat.Word:
                    await Task.Run(() => ExportService.WriteDocx(path, meeting.Title, segments, meeting.CapturedLocalTime));
                    break;
                case ExportFormat.Subtitles:
                    await WriteTextExportAsync(path, ExportService.BuildSrt(segments));
                    break;
                default:
                    await WriteTextExportAsync(path, ExportService.BuildMarkdown(meeting.Title, segments, meeting.CapturedLocalTime));
                    break;
            }
            StatusText.Text = status;
        }
        catch (Exception ex) { StatusText.Text = AppStrings.Format(nameof(AppStrings.StatusExportFailedFormat), ex.Message); }
    }

    private async void CopyPrompt_Click(object sender, RoutedEventArgs e)
    {
        if (_activeMeeting is not { } meeting || _currentSegments.Count == 0)
        {
            StatusText.Text = AppStrings.StatusNothingToCopy;
            return;
        }

        var prompt = ExportService.BuildLlmSummaryPrompt(meeting.Title, _currentSegments, capturedLocal: meeting.CapturedLocalTime);
        var content = new StackPanel { Spacing = 12 };
        content.Children.Add(new TextBlock { Text = AppStrings.Get("ExternalAiCopyBody"), TextWrapping = TextWrapping.Wrap });
        var preview = new TextBox { Text = prompt, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MaxHeight = 250 };
        content.Children.Add(preview);

        try
        {
            var dialog = new ContentDialog
            {
                XamlRoot = Content.XamlRoot,
                Title = AppStrings.Get("ExternalAiCopyTitle"),
                Content = content,
                PrimaryButtonText = AppStrings.Get("CopyAction"),
                CloseButtonText = AppStrings.DialogCancel,
                DefaultButton = ContentDialogButton.Close
            };
            preview.TextChanged += (_, _) => dialog.IsPrimaryButtonEnabled = !string.IsNullOrWhiteSpace(preview.Text);
            if (await dialog.ShowAsync() == ContentDialogResult.Primary)
                StatusText.Text = TryCopyToClipboard(preview.Text) ? AppStrings.StatusPromptCopied : AppStrings.StatusClipboardBusy;
        }
        catch (Exception ex) { StatusText.Text = AppStrings.Format(nameof(AppStrings.StatusExportFailedFormat), ex.Message); }
    }

    private async Task<string?> PickSavePathAsync(string title, string extension, string fileType)
    {
        var picker = new FileSavePicker { SuggestedFileName = FilenameSanitizer.Sanitize(title, AppStrings.DefaultMeetingFilename) };
        picker.FileTypeChoices.Add(fileType, [extension]);
        WinRT.Interop.InitializeWithWindow.Initialize(picker, WindowHandle);
        return (await picker.PickSaveFileAsync())?.Path;
    }

    private static async Task WriteTextExportAsync(string path, string text)
    {
        var temporaryPath = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            await File.WriteAllTextAsync(temporaryPath, text);
            File.Move(temporaryPath, path, overwrite: true);
        }
        finally
        {
            try { File.Delete(temporaryPath); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static bool TryCopyToClipboard(string text)
    {
        try
        {
            var package = new DataPackage();
            package.SetText(text);
            var options = new ClipboardContentOptions { IsAllowedInHistory = false, IsRoamable = false };
            return Clipboard.SetContentWithOptions(package, options);
        }
        catch (Exception)
        {
            return false;
        }
    }
}
