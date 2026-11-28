using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security;
using System.Text;
using QuietLog.Core.Models;

namespace QuietLog.Core.Services;

public static class ExportService
{
    public static string BuildMarkdown(string title, IReadOnlyList<TranscriptSegment> segments)
    {
        var safeTitle = string.IsNullOrWhiteSpace(title) ? "Untitled Meeting" : title.Trim();
        var sb = new StringBuilder();
        sb.AppendLine($"# {safeTitle}");
        sb.AppendLine($"_Captured offline with QuietLog by Preetam Shenoy · {DateTime.Now:yyyy-MM-dd HH:mm}_");
        sb.AppendLine();

        var pins = segments.Where(s => !string.IsNullOrEmpty(s.Tag)).ToList();
        if (pins.Count > 0)
        {
            sb.AppendLine("## Pinned Decisions & Actions");
            foreach (var p in pins)
                sb.AppendLine($"- **[{FormatMinSec(p.Start)}] [{p.Tag}]** {p.Text}");
            sb.AppendLine();
        }

        sb.AppendLine("## Full Transcript");
        if (segments.Count == 0)
        {
            sb.AppendLine("_No transcript segments recorded._");
        }
        else
        {
            foreach (var s in segments)
            {
                var tagPrefix = string.IsNullOrEmpty(s.Tag) ? "" : $"[{s.Tag}] ";
                sb.AppendLine($"**[{FormatMinSec(s.Start)}] {s.Speaker}:** {tagPrefix}{s.Text}  ");
            }
        }
        return sb.ToString();
    }

    public static string BuildSrt(IReadOnlyList<TranscriptSegment> segments)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < segments.Count; i++)
        {
            var s = segments[i];
            var end = s.End > s.Start ? s.End : s.Start.Add(TimeSpan.FromSeconds(3));
            sb.AppendLine((i + 1).ToString());
            sb.AppendLine($"{FormatSrtTime(s.Start)} --> {FormatSrtTime(end)}");
            sb.AppendLine($"{s.Speaker}: {s.Text}");
            sb.AppendLine();
        }
        return sb.ToString();
    }

    public static void WriteDocx(string outputPath, string title, IReadOnlyList<TranscriptSegment> segments)
    {
        var safeTitle = string.IsNullOrWhiteSpace(title) ? "Untitled Meeting" : title.Trim();
        var bodyXml = new StringBuilder();
        bodyXml.Append(DocxParagraph(safeTitle, bold: true, fontSizeHalfPt: 32));
        bodyXml.Append(DocxParagraph($"Captured offline with QuietLog by Preetam Shenoy ({DateTime.Now:yyyy-MM-dd HH:mm})", bold: false, fontSizeHalfPt: 18));

        foreach (var s in segments)
        {
            var tag = string.IsNullOrEmpty(s.Tag) ? "" : $" [{s.Tag}]";
            bodyXml.Append(DocxParagraph($"[{FormatMinSec(s.Start)}] {s.Speaker}{tag}: {s.Text}", bold: false, fontSizeHalfPt: 22));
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

        if (File.Exists(outputPath)) File.Delete(outputPath);
        using var zip = ZipFile.Open(outputPath, ZipArchiveMode.Create);
        WriteZipEntry(zip, "[Content_Types].xml", contentTypesXml);
        WriteZipEntry(zip, "_rels/.rels", relsXml);
        WriteZipEntry(zip, "word/document.xml", documentXml);
    }

    public static string BuildLlmSummaryPrompt(string title, IReadOnlyList<TranscriptSegment> segments)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Summarize the following meeting transcript into: (1) Key Decisions, (2) Action Items with Owners, and (3) Open Risks.");
        sb.AppendLine();
        sb.Append(BuildMarkdown(title, segments));
        return sb.ToString();
    }

    private static string FormatMinSec(TimeSpan ts)
        => $"{(int)ts.TotalMinutes:00}:{ts.Seconds:00}";

    private static string FormatSrtTime(TimeSpan ts)
        => $"{(int)ts.TotalHours:00}:{ts.Minutes:00}:{ts.Seconds:00},{ts.Milliseconds:000}";

    private static string DocxParagraph(string text, bool bold, int fontSizeHalfPt)
    {
        var escaped = SecurityElement.Escape(text) ?? string.Empty;
        var bTag = bold ? "<w:b/>" : string.Empty;
        return $"<w:p><w:r><w:rPr>{bTag}<w:sz w:val=\"{fontSizeHalfPt}\"/></w:rPr><w:t xml:space=\"preserve\">{escaped}</w:t></w:r></w:p>";
    }

    private static void WriteZipEntry(ZipArchive zip, string entryName, string content)
    {
        var entry = zip.CreateEntry(entryName);
        using var writer = new StreamWriter(entry.Open(), Encoding.UTF8);
        writer.Write(content);
    }
}
