using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using QuietLog.Core.Models;
using QuietLog.Core.Resources;
using Whisper.net;
using Whisper.net.Ggml;

namespace QuietLog.Services;

public enum LocalModelProfile
{
    FastTiny,
    BalancedBase,
    AccurateSmall
}

public sealed class WhisperTranscriptionService
{
    private readonly string _modelsDir;

    public WhisperTranscriptionService()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        _modelsDir = Path.Combine(appData, "QuietLog", "Models");
        Directory.CreateDirectory(_modelsDir);
    }

    private static GgmlType MapModel(LocalModelProfile profile) => profile switch
    {
        LocalModelProfile.FastTiny => GgmlType.Tiny,
        LocalModelProfile.AccurateSmall => GgmlType.Small,
        _ => GgmlType.Base
    };

    public async Task<string> EnsureModelAsync(
        LocalModelProfile profile,
        IProgress<string>? statusProgress = null,
        CancellationToken ct = default)
    {
        var ggml = MapModel(profile);
        var modelPath = Path.Combine(_modelsDir, $"ggml-{ggml.ToString().ToLowerInvariant()}.bin");
        if (File.Exists(modelPath)) return modelPath;

        statusProgress?.Report(AppStrings.Format(nameof(AppStrings.DownloadingModelFormat), ggml));
        var tempPath = modelPath + ".downloading";
        using (var modelStream = await WhisperGgmlDownloader.GetGgmlModelAsync(ggml, cancellationToken: ct))
        await using (var fileWriter = File.Create(tempPath))
        {
            await modelStream.CopyToAsync(fileWriter, ct);
        }
        File.Move(tempPath, modelPath, overwrite: true);
        return modelPath;
    }

    public async Task<List<TranscriptSegment>> TranscribeWavAsync(
        string wav16kPath,
        string speakerLabel,
        string modelPath,
        string language = "auto",
        CancellationToken ct = default)
    {
        var results = new List<TranscriptSegment>();
        using var factory = WhisperFactory.FromPath(modelPath);
        using var processor = factory.CreateBuilder()
            .WithLanguage(language)
            .Build();

        await using var stream = File.OpenRead(wav16kPath);
        await foreach (var seg in processor.ProcessAsync(stream, ct))
        {
            var text = seg.Text?.Trim();
            if (!string.IsNullOrWhiteSpace(text))
            {
                results.Add(new TranscriptSegment(seg.Start, seg.End, speakerLabel, text));
            }
        }
        return results;
    }
}
