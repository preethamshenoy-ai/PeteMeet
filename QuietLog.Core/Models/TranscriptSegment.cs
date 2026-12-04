using System.Globalization;
using QuietLog.Core.Resources;

namespace QuietLog.Core.Models;

public enum TranscriptSpeaker { Unspecified, Me, Remote, Pin }

public enum TranscriptPin { None, Decision, Action, Other }

public sealed record TranscriptSegment(
    TimeSpan Start,
    TimeSpan End,
    string Speaker,
    string Text,
    string? Tag = null,
    long Id = 0,
    TranscriptSpeaker SpeakerId = TranscriptSpeaker.Unspecified,
    TranscriptPin PinId = TranscriptPin.None)
{
    private static readonly CultureInfo[] LegacyCultures =
        new[] { "en-US", "de", "es", "fr", "hi", "ja" }
            .Select(CultureInfo.GetCultureInfo).ToArray();

    private static readonly Dictionary<string, TranscriptSpeaker> LegacySpeakers = BuildLabelMap(
        (nameof(AppStrings.SpeakerMe), TranscriptSpeaker.Me),
        (nameof(AppStrings.SpeakerRemote), TranscriptSpeaker.Remote),
        (nameof(AppStrings.SpeakerPin), TranscriptSpeaker.Pin));

    private static readonly Dictionary<string, TranscriptPin> LegacyPins = BuildLabelMap(
        (nameof(AppStrings.TagDecision), TranscriptPin.Decision),
        (nameof(AppStrings.TagAction), TranscriptPin.Action));

    public TranscriptSpeaker SpeakerKind => SpeakerId != TranscriptSpeaker.Unspecified
        ? SpeakerId
        : LegacySpeakers.GetValueOrDefault(Speaker);

    public TranscriptPin PinKind => PinId != TranscriptPin.None
        ? PinId
        : string.IsNullOrEmpty(Tag) ? TranscriptPin.None : LegacyPins.GetValueOrDefault(Tag, TranscriptPin.Other);

    public string GetSpeakerLabel(CultureInfo? culture = null) => SpeakerKind switch
    {
        TranscriptSpeaker.Me => AppStrings.Get(nameof(AppStrings.SpeakerMe), culture),
        TranscriptSpeaker.Remote => AppStrings.Get(nameof(AppStrings.SpeakerRemote), culture),
        TranscriptSpeaker.Pin => AppStrings.Get(nameof(AppStrings.SpeakerPin), culture),
        _ => Speaker
    };

    public string? GetPinLabel(CultureInfo? culture = null) => PinKind switch
    {
        TranscriptPin.Decision => AppStrings.Get(nameof(AppStrings.TagDecision), culture),
        TranscriptPin.Action => AppStrings.Get(nameof(AppStrings.TagAction), culture),
        _ => Tag
    };

    private static Dictionary<string, T> BuildLabelMap<T>(params (string Resource, T Id)[] entries) =>
        (from culture in LegacyCultures
         from entry in entries
         select (Label: AppStrings.Get(entry.Resource, culture), entry.Id))
        .Distinct()
        .ToDictionary(item => item.Label, item => item.Id, StringComparer.Ordinal);
}

[Flags]
public enum CaptureWarnings
{
    None = 0,
    RemoteMissing = 1,
    MicrophoneMissing = 2,
    Interrupted = 4,
    NoSpeech = 8
}

public sealed record MeetingSummary(
    long Id,
    string Title,
    string CreatedLocal,
    int DurationSeconds,
    DateTime CapturedLocalTime = default,
    CaptureWarnings CaptureWarnings = CaptureWarnings.None);

public sealed record MeetingSearchResult(
    MeetingSummary Summary,
    string Snippet,
    TimeSpan? MatchStart = null,
    long? SegmentId = null);
