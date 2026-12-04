using System.Globalization;
using System.Resources;

namespace QuietLog.Core.Resources;

/// <summary>
/// Provides localized strings for QuietLog.Core and shared UI status/export messages
/// using <see cref="CultureInfo.CurrentUICulture"/>.
/// </summary>
public static class AppStrings
{
    private static readonly ResourceManager s_resourceManager =
        new("QuietLog.Core.Resources.AppStrings", typeof(AppStrings).Assembly);

    public static ResourceManager ResourceManager => s_resourceManager;

    public static string Get(string key, CultureInfo? culture = null)
        => s_resourceManager.GetString(key, culture ?? CultureInfo.CurrentUICulture) ?? key;

    public static string Format(string key, params object[] args)
        => string.Format(CultureInfo.CurrentUICulture, Get(key), args);

    public static string Format(CultureInfo culture, string key, params object[] args)
        => string.Format(culture, Get(key, culture), args);

    public static string WindowTitle => Get(nameof(WindowTitle));
    public static string UntitledMeeting => Get(nameof(UntitledMeeting));
    public static string DefaultMeetingTitleFormat => Get(nameof(DefaultMeetingTitleFormat));
    public static string DefaultMeetingFilename => Get(nameof(DefaultMeetingFilename));
    public static string MarkdownCaptureHeader => Get(nameof(MarkdownCaptureHeader));
    public static string DocxCaptureHeader => Get(nameof(DocxCaptureHeader));
    public static string MarkdownPinsHeading => Get(nameof(MarkdownPinsHeading));
    public static string MarkdownTranscriptHeading => Get(nameof(MarkdownTranscriptHeading));
    public static string MarkdownNoSegments => Get(nameof(MarkdownNoSegments));
    public static string LlmSummaryPromptInstruction => Get(nameof(LlmSummaryPromptInstruction));
    public static string SpeakerRemote => Get(nameof(SpeakerRemote));
    public static string SpeakerMe => Get(nameof(SpeakerMe));
    public static string SpeakerPin => Get(nameof(SpeakerPin));
    public static string TagDecision => Get(nameof(TagDecision));
    public static string TagAction => Get(nameof(TagAction));
    public static string PinMarkedTextFormat => Get(nameof(PinMarkedTextFormat));
    public static string StatusPinnedFormat => Get(nameof(StatusPinnedFormat));
    public static string StatusReady => Get(nameof(StatusReady));
    public static string StatusRecordingOffline => Get(nameof(StatusRecordingOffline));
    public static string StatusRecordingActiveFormat => Get(nameof(StatusRecordingActiveFormat));
    public static string StatusRecordingLimitWarningFormat => Get(nameof(StatusRecordingLimitWarningFormat));
    public static string StatusFreeLimitReached => Get(nameof(StatusFreeLimitReached));
    public static string StatusPreparingWhisper => Get(nameof(StatusPreparingWhisper));
    public static string StatusTranscribing => Get(nameof(StatusTranscribing));
    public static string StatusSavedLocallyFormat => Get(nameof(StatusSavedLocallyFormat));
    public static string StatusStartupWarningFormat => Get(nameof(StatusStartupWarningFormat));
    public static string StatusAudioErrorFormat => Get(nameof(StatusAudioErrorFormat));
    public static string StatusTranscriptionFailedFormat => Get(nameof(StatusTranscriptionFailedFormat));
    public static string StatusExportFailedFormat => Get(nameof(StatusExportFailedFormat));
    public static string StatusPurchaseErrorFormat => Get(nameof(StatusPurchaseErrorFormat));
    public static string StatusNothingToExport => Get(nameof(StatusNothingToExport));
    public static string StatusNothingToCopy => Get(nameof(StatusNothingToCopy));
    public static string StatusExportedMd => Get(nameof(StatusExportedMd));
    public static string StatusExportedDocx => Get(nameof(StatusExportedDocx));
    public static string StatusExportedSrt => Get(nameof(StatusExportedSrt));
    public static string StatusPromptCopied => Get(nameof(StatusPromptCopied));
    public static string StatusConsentCopied => Get(nameof(StatusConsentCopied));
    public static string StatusClipboardBusy => Get(nameof(StatusClipboardBusy));
    public static string StatusVaultSearchProRequired => Get(nameof(StatusVaultSearchProRequired));
    public static string StatusDocxProRequired => Get(nameof(StatusDocxProRequired));
    public static string StatusSrtProRequired => Get(nameof(StatusSrtProRequired));
    public static string StatusProUnlocked => Get(nameof(StatusProUnlocked));
    public static string ButtonStartRecording => Get(nameof(ButtonStartRecording));
    public static string ButtonStopAndTranscribe => Get(nameof(ButtonStopAndTranscribe));
    public static string ButtonRetryTranscription => Get(nameof(ButtonRetryTranscription));
    public static string DialogBeforeRecordingTitle => Get(nameof(DialogBeforeRecordingTitle));
    public static string DialogBeforeRecordingContent => Get(nameof(DialogBeforeRecordingContent));
    public static string DialogContinue => Get(nameof(DialogContinue));
    public static string DialogCancel => Get(nameof(DialogCancel));
    public static string ConsentNoticeText => Get(nameof(ConsentNoticeText));
    public static string StatusAudioInterruptedSaved => Get(nameof(StatusAudioInterruptedSaved));
    public static string StatusProUnavailable => Get(nameof(StatusProUnavailable));
    public static string FileTypeMarkdown => Get(nameof(FileTypeMarkdown));
    public static string FileTypeWordDocument => Get(nameof(FileTypeWordDocument));
    public static string FileTypeSubRip => Get(nameof(FileTypeSubRip));
    public static string DownloadingModelFormat => Get(nameof(DownloadingModelFormat));
    public static string DialogMicrophoneBlockedTitle => Get(nameof(DialogMicrophoneBlockedTitle));
    public static string DialogMicrophoneBlockedContent => Get(nameof(DialogMicrophoneBlockedContent));
    public static string DialogOpenSettings => Get(nameof(DialogOpenSettings));
    public static string StatusMicrophoneBlocked => Get(nameof(StatusMicrophoneBlocked));
    public static string StatusNoMicrophone => Get(nameof(StatusNoMicrophone));
    public static string ModelStateReady => Get(nameof(ModelStateReady));
    public static string ModelStateNotDownloadedFormat => Get(nameof(ModelStateNotDownloadedFormat));
    public static string ModelDownloadProgressFormat => Get(nameof(ModelDownloadProgressFormat));
    public static string StatusModelDownloaded => Get(nameof(StatusModelDownloaded));
    public static string StatusModelDownloadCancelled => Get(nameof(StatusModelDownloadCancelled));
    public static string StatusModelDownloadFailed => Get(nameof(StatusModelDownloadFailed));
    public static string ButtonNewRecording => Get(nameof(ButtonNewRecording));
    public static string ButtonCurrentRecording => Get(nameof(ButtonCurrentRecording));
    public static string DurationMinutesFormat => Get(nameof(DurationMinutesFormat));
    public static string PinCountOne => Get(nameof(PinCountOne));
    public static string PinCountFormat => Get(nameof(PinCountFormat));
    public static string PinnedAtFormat => Get(nameof(PinnedAtFormat));
    public static string HighlightsTabFormat => Get(nameof(HighlightsTabFormat));
    public static string MeetingNoSpeech => Get(nameof(MeetingNoSpeech));
    public static string MeetingNoPins => Get(nameof(MeetingNoPins));
    public static string StatusFinishBeforeClosing => Get(nameof(StatusFinishBeforeClosing));
}
