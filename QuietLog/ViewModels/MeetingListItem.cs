using QuietLog.Core.Models;
using QuietLog.Core.Resources;

namespace QuietLog.ViewModels;

public sealed class MeetingListItem
{
    public MeetingListItem(MeetingSummary summary, MeetingSearchResult? match = null)
    {
        Summary = summary;
        Match = match;
        Title = summary.Title;
        Meta = $"{summary.CreatedLocal} · {FormatDuration(summary.DurationSeconds)}";
        MatchExcerpt = match?.MatchStart is TimeSpan time
            ? $"{TranscriptRow.FormatTime(time)} · {match.Snippet}" : match?.Snippet ?? string.Empty;
    }

    public MeetingSummary Summary { get; }
    public MeetingSearchResult? Match { get; }
    public string Title { get; }
    public string Meta { get; }
    public string MatchExcerpt { get; }
    public bool HasMatch => !string.IsNullOrWhiteSpace(MatchExcerpt);

    public static string FormatDuration(int seconds) =>
        AppStrings.Format(nameof(AppStrings.DurationMinutesFormat), Math.Max(1, (int)Math.Ceiling(seconds / 60.0)));

    public static string FormatPinCount(int count) =>
        count == 1 ? AppStrings.PinCountOne : AppStrings.Format(nameof(AppStrings.PinCountFormat), count);
}
