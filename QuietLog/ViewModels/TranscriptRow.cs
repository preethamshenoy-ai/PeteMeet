using System;
using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using QuietLog.Core.Models;
using QuietLog.Core.Resources;

namespace QuietLog.ViewModels;

/// <summary>One line of a meeting transcript: either something a speaker said or a pin.</summary>
public sealed class TranscriptRow
{
    private const string DecisionGlyph = ""; // Flag
    private const string ActionGlyph = "";   // CheckboxComposite

    public bool IsPin { get; private init; }
    public string Speaker { get; private init; } = string.Empty;
    public string Initial { get; private init; } = string.Empty;
    public string Time { get; private init; } = string.Empty;
    public string Text { get; private init; } = string.Empty;
    public string Tag { get; private init; } = string.Empty;
    public string PinLabel { get; private init; } = string.Empty;
    public string Glyph { get; private init; } = string.Empty;
    public Brush? AvatarBackground { get; private init; }
    public Brush? AvatarForeground { get; private init; }

    public static TranscriptRow From(TranscriptSegment segment)
    {
        var time = FormatTime(segment.Start);
        if (!string.IsNullOrEmpty(segment.Tag))
        {
            return new TranscriptRow
            {
                IsPin = true,
                Tag = segment.Tag,
                Time = time,
                Glyph = segment.Tag == AppStrings.TagDecision ? DecisionGlyph : ActionGlyph,
                PinLabel = AppStrings.Format(nameof(AppStrings.PinnedAtFormat), segment.Tag, time)
            };
        }

        var isMe = segment.Speaker == AppStrings.SpeakerMe;
        return new TranscriptRow
        {
            Speaker = segment.Speaker,
            Initial = InitialOf(segment.Speaker),
            Time = time,
            Text = segment.Text,
            AvatarBackground = ThemeBrush(isMe ? "AccentFillColorDefaultBrush" : "SystemFillColorSolidNeutralBackgroundBrush"),
            AvatarForeground = ThemeBrush(isMe ? "TextOnAccentFillColorPrimaryBrush" : "TextFillColorPrimaryBrush")
        };
    }

    public static string FormatTime(TimeSpan at)
        => at.TotalHours >= 1
            ? at.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture)
            : at.ToString(@"mm\:ss", CultureInfo.InvariantCulture);

    private static string InitialOf(string speaker)
    {
        var trimmed = speaker.Trim();
        return trimmed.Length == 0
            ? "?"
            : StringInfo.GetNextTextElement(trimmed).ToUpper(CultureInfo.CurrentCulture);
    }

    private static Brush? ThemeBrush(string key)
    {
        try { return Application.Current.Resources[key] as Brush; }
        catch (Exception) { return null; }
    }
}
