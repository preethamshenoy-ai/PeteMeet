using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using QuietLog.Core.Models;
using QuietLog.Core.Resources;

namespace QuietLog.ViewModels;

public sealed class TranscriptRow
{
    public long SegmentId { get; private init; }
    public long? EvidenceSegmentId { get; private init; }
    public bool IsPin { get; private init; }
    public string Speaker { get; private init; } = string.Empty;
    public string Initial { get; private init; } = string.Empty;
    public string Time { get; private init; } = string.Empty;
    public string Text { get; private init; } = string.Empty;
    public string Tag { get; private init; } = string.Empty;
    public string PinLabel { get; private init; } = string.Empty;
    public string PinExcerpt { get; private init; } = string.Empty;
    public string Glyph { get; private init; } = string.Empty;
    public Brush? AvatarBackground { get; private init; }
    public Brush? AvatarForeground { get; private init; }
    public string AccessibleText => IsPin ? $"{PinLabel}. {PinExcerpt}" : $"{Speaker}, {Time}. {Text}";

    public static TranscriptRow From(TranscriptSegment segment, TranscriptSegment? evidence = null)
    {
        var time = FormatTime(segment.Start);
        var label = segment.GetPinLabel();
        if (segment.PinKind != TranscriptPin.None)
        {
            return new TranscriptRow
            {
                SegmentId = segment.Id,
                EvidenceSegmentId = evidence?.Id,
                IsPin = true,
                Tag = label ?? string.Empty,
                Time = time,
                Glyph = segment.PinKind == TranscriptPin.Decision ? "\uE7C1" : "\uE73A",
                PinLabel = AppStrings.Format(nameof(AppStrings.PinnedAtFormat), label ?? string.Empty, time),
                PinExcerpt = evidence?.Text ?? AppStrings.Get("NoNearbySpeech")
            };
        }

        var speaker = segment.GetSpeakerLabel();
        var isMe = segment.SpeakerKind == TranscriptSpeaker.Me;
        return new TranscriptRow
        {
            SegmentId = segment.Id,
            Speaker = speaker,
            Initial = InitialOf(speaker),
            Time = time,
            Text = segment.Text,
            AvatarBackground = ThemeBrush(isMe ? "AccentFillColorDefaultBrush" : "SystemFillColorSolidNeutralBackgroundBrush"),
            AvatarForeground = ThemeBrush(isMe ? "TextOnAccentFillColorPrimaryBrush" : "TextFillColorPrimaryBrush")
        };
    }

    public static string FormatTime(TimeSpan at) => at.TotalHours >= 1
        ? FormattableString.Invariant($"{(long)at.TotalHours}:{at.Minutes:00}:{at.Seconds:00}")
        : at.ToString(@"mm\:ss", CultureInfo.InvariantCulture);

    private static string InitialOf(string speaker)
    {
        var trimmed = speaker.Trim();
        return trimmed.Length == 0 ? "?" : StringInfo.GetNextTextElement(trimmed).ToUpper(CultureInfo.CurrentCulture);
    }

    private static Brush? ThemeBrush(string key) =>
        Application.Current.Resources.TryGetValue(key, out var brush) ? brush as Brush : null;
}
