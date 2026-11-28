using System;

namespace QuietLog.Core.Models;

public sealed record TranscriptSegment(
    TimeSpan Start,
    TimeSpan End,
    string Speaker,
    string Text,
    string? Tag = null);

public sealed record MeetingSummary(
    long Id,
    string Title,
    string CreatedLocal,
    int DurationSeconds);
