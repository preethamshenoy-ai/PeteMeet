using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security;
using System.Text;
using QuietLog.Core.Models;
using QuietLog.Core.Resources;

namespace QuietLog.Core.Services;

public static class ExportService
{
    public static string BuildMarkdown(
        string title,
        IReadOnlyList<TranscriptSegment> segments,
        DateTime? capturedLocal = null,
        CultureInfo? culture = null)
    {
        var uiCulture = culture ?? CultureInfo.CurrentUICulture;
        var formatCulture = culture ?? CultureInfo.CurrentCulture;
        var safeTitle = string.IsNullOrWhiteSpace(title)
            ? AppStrings.Get(nameof(AppStrings.UntitledMeeting), uiCulture)
            : title.Trim();
        var timestamp = (capturedLocal ?? DateTime.Now).ToString("g", formatCulture);

        var sb = new StringBuilder();
        sb.AppendLine($"# {safeTitle}");
        sb.AppendLine($"_{AppStrings.Format(uiCulture, nameof(AppStrings.MarkdownCaptureHeader), timestamp)}_");
        sb.AppendLine();

        var pins = segments.Where(s => s.PinKind != TranscriptPin.None).ToList();
        if (pins.Count > 0)
        {
            sb.AppendLine($"## {AppStrings.Get(nameof(AppStrings.MarkdownPinsHeading), uiCulture)}");
            foreach (var p in pins)
                sb.AppendLine($"- **[{FormatMinSec(p.Start)}] [{p.GetPinLabel(uiCulture)}]** {p.Text}");
            sb.AppendLine();
        }

        sb.AppendLine($"## {AppStrings.Get(nameof(AppStrings.MarkdownTranscriptHeading), uiCulture)}");
        if (segments.Count == 0)
        {
            sb.AppendLine($"_{AppStrings.Get(nameof(AppStrings.MarkdownNoSegments), uiCulture)}_");
        }
        else
        {
            foreach (var s in segments)
            {
                var tag = s.GetPinLabel(uiCulture);
                var tagPrefix = string.IsNullOrEmpty(tag) ? "" : $"[{tag}] ";
                sb.AppendLine($"**[{FormatMinSec(s.Start)}] {s.GetSpeakerLabel(uiCulture)}:** {tagPrefix}{s.Text}  ");
            }
        }
        return sb.ToString();
    }

    public static string BuildSrt(IReadOnlyList<TranscriptSegment> segments)
    {
        var sb = new StringBuilder();
        var cueNumber = 0;
        foreach (var segment in segments.Where(s => s.PinKind == TranscriptPin.None
            && s.SpeakerKind != TranscriptSpeaker.Pin && !string.IsNullOrWhiteSpace(s.Text)))
        {
            var start = segment.Start < TimeSpan.Zero ? TimeSpan.Zero : segment.Start;
            var end = segment.End > start ? segment.End : start.Add(TimeSpan.FromSeconds(3));
            sb.AppendLine((++cueNumber).ToString(CultureInfo.InvariantCulture));
            sb.AppendLine($"{FormatSrtTime(start)} --> {FormatSrtTime(end)}");
            sb.AppendLine($"{segment.GetSpeakerLabel()}: {string.Join(" ", segment.Text.Split(['\r', '\n'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))}");
            sb.AppendLine();
        }
        return sb.ToString();
    }

    public static void WriteDocx(
        string outputPath,
        string title,
        IReadOnlyList<TranscriptSegment> segments,
        DateTime? capturedLocal = null,
        CultureInfo? culture = null)
    {
        var uiCulture = culture ?? CultureInfo.CurrentUICulture;
        var formatCulture = culture ?? CultureInfo.CurrentCulture;
        var safeTitle = string.IsNullOrWhiteSpace(title)
            ? AppStrings.Get(nameof(AppStrings.UntitledMeeting), uiCulture)
            : title.Trim();
        var timestamp = (capturedLocal ?? DateTime.Now).ToString("g", formatCulture);

        var bodyXml = new StringBuilder();
        bodyXml.Append(DocxParagraph(safeTitle, bold: true, fontSizeHalfPt: 32));
        bodyXml.Append(DocxParagraph(AppStrings.Format(uiCulture, nameof(AppStrings.DocxCaptureHeader), timestamp), bold: false, fontSizeHalfPt: 18));

        foreach (var s in segments)
        {
            var label = s.GetPinLabel(uiCulture);
            var tag = string.IsNullOrEmpty(label) ? "" : $" [{label}]";
            bodyXml.Append(DocxParagraph($"[{FormatMinSec(s.Start)}] {s.GetSpeakerLabel(uiCulture)}{tag}: {s.Text}", bold: false, fontSizeHalfPt: 22));
        }

        var documentXml =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<w:document xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\">" +
            $"<w:body>{bodyXml}</w:body></w:document>";

        const string contentTypesXml =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
            "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>" +
            "<Default Extension=\"xml\" ContentType=\"application/xml\"/>" +
            "<Override PartName=\"/word/document.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml\"/>" +
            "</Types>";

        const string relsXml =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
            "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
            "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"word/document.xml\"/>" +
            "</Relationships>";

        var destination = Path.GetFullPath(outputPath);
        var temporaryFile = Path.Combine(Path.GetDirectoryName(destination)!, $".quietlog-{Guid.NewGuid():N}.tmp");
        try
        {
            using (var zip = ZipFile.Open(temporaryFile, ZipArchiveMode.Create))
            {
                WriteZipEntry(zip, "[Content_Types].xml", contentTypesXml);
                WriteZipEntry(zip, "_rels/.rels", relsXml);
                WriteZipEntry(zip, "word/document.xml", documentXml);
            }
            File.Move(temporaryFile, destination, overwrite: true);
        }
        finally
        {
            try { File.Delete(temporaryFile); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    public static string BuildLlmSummaryPrompt(
        string title,
        IReadOnlyList<TranscriptSegment> segments,
        CultureInfo? culture = null,
        DateTime? capturedLocal = null)
    {
        var uiCulture = culture ?? CultureInfo.CurrentUICulture;
        var sb = new StringBuilder();
        sb.AppendLine(AppStrings.Get(nameof(AppStrings.LlmSummaryPromptInstruction), uiCulture));
        sb.AppendLine();
        sb.Append(BuildMarkdown(title, segments, capturedLocal, uiCulture));
        return sb.ToString();
    }

    private static string FormatMinSec(TimeSpan ts)
        => string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}", (int)ts.TotalMinutes, ts.Seconds);

    private static string FormatSrtTime(TimeSpan ts)
        => string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}:{2:00},{3:000}", (int)ts.TotalHours, ts.Minutes, ts.Seconds, ts.Milliseconds);

    private static string DocxParagraph(string text, bool bold, int fontSizeHalfPt)
    {
        var validXml = new StringBuilder(text.Length);
        foreach (var rune in text.EnumerateRunes())
        {
            if (rune.Value is 0x9 or 0xA or 0xD or >= 0x20 and <= 0xD7FF
                or >= 0xE000 and <= 0xFFFD or >= 0x10000 and <= 0x10FFFF)
                validXml.Append(rune.ToString());
        }
        var escaped = SecurityElement.Escape(validXml.ToString()) ?? string.Empty;
        var bTag = bold ? "<w:b/>" : string.Empty;
        return string.Format(
            CultureInfo.InvariantCulture,
            "<w:p><w:r><w:rPr>{0}<w:sz w:val=\"{1}\"/></w:rPr><w:t xml:space=\"preserve\">{2}</w:t></w:r></w:p>",
            bTag,
            fontSizeHalfPt,
            escaped);
    }

    private static void WriteZipEntry(ZipArchive zip, string entryName, string content)
    {
        var entry = zip.CreateEntry(entryName);
        using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
        writer.Write(content);
    }
}
