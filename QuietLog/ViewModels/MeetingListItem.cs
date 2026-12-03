using System;
using QuietLog.Core.Models;
using QuietLog.Core.Resources;

namespace QuietLog.ViewModels;

/// <summary>A meeting in the sidebar: its title, and when it was recorded and for how long.</summary>
public sealed class MeetingListItem
{
    public MeetingListItem(MeetingSummary summary)
    {
        Summary = summary;
        Title = summary.Title;
        Meta = $"{summary.CreatedLocal} · {FormatDuration(summary.DurationSeconds)}";
    }

    public MeetingSummary Summary { get; }
    public string Title { get; }
    public string Meta { get; }

    public static string FormatDuration(int seconds)
        => AppStrings.Format(nameof(AppStrings.DurationMinutesFormat), Math.Max(1, (int)Math.Ceiling(seconds / 60.0)));

    public static string FormatPinCount(int count)
        => count == 1 ? AppStrings.PinCountOne : AppStrings.Format(nameof(AppStrings.PinCountFormat), count);
}
