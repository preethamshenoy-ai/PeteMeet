using System;
using System.Collections.Generic;
using System.Linq;
using QuietLog.Core.Models;

namespace QuietLog.Core.Policies;

public static class FreeTierPolicy
{
    public static readonly TimeSpan FreeRecordingLimit = TimeSpan.FromMinutes(20);
    public static readonly TimeSpan WarningLeadTime = TimeSpan.FromMinutes(1);

    public static bool ShouldStopRecording(bool isPro, TimeSpan elapsed)
        => !isPro && elapsed >= FreeRecordingLimit;

    public static bool ShouldShowLimitWarning(bool isPro, TimeSpan elapsed)
        => !isPro && elapsed >= (FreeRecordingLimit - WarningLeadTime) && elapsed < FreeRecordingLimit;

    public static bool CanUseVaultSearch(bool isPro) => isPro;
    public static bool CanExportDocxOrSrt(bool isPro) => isPro;

    public static List<TranscriptSegment> MergeChronologically(
        IEnumerable<TranscriptSegment> pins,
        IEnumerable<TranscriptSegment> remoteSegments,
        IEnumerable<TranscriptSegment> meSegments)
    {
        return pins
            .Concat(remoteSegments)
            .Concat(meSegments)
            .Where(s => !string.IsNullOrWhiteSpace(s.Text))
            .OrderBy(s => s.Start)
            .ThenBy(s => s.Speaker, StringComparer.Ordinal)
            .ToList();
    }
}
