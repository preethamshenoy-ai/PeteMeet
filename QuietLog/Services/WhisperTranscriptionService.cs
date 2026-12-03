using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using QuietLog.Core.Models;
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

    /// <summary>Download size shown in the model picker, used because the download stream has no length.</summary>
    public static int ApproximateSizeMb(LocalModelProfile profile) => profile switch
    {
        LocalModelProfile.FastTiny => 75,
        LocalModelProfile.AccurateSmall => 466,
        _ => 142
    };

    public static string ModelName(LocalModelProfile profile) => MapModel(profile).ToString();

    public string GetModelPath(LocalModelProfile profile)
        => Path.Combine(_modelsDir, $"ggml-{MapModel(profile).ToString().ToLowerInvariant()}.bin");

    public bool IsModelDownloaded(LocalModelProfile profile) => File.Exists(GetModelPath(profile));

    /// <summary>
    /// Downloads the model once and reports progress in whole megabytes. A cancelled or failed
    /// download leaves no partial file behind, so the model never shows as ready by mistake.
    /// </summary>
    public async Task<string> DownloadModelAsync(
        LocalModelProfile profile,
        IProgress<long>? receivedMb = null,
        CancellationToken ct = default)
    {
        var modelPath = GetModelPath(profile);
        if (File.Exists(modelPath)) return modelPath;

        var tempPath = modelPath + ".downloading";
        try
        {
            using (var modelStream = await WhisperGgmlDownloader.GetGgmlModelAsync(MapModel(profile), cancellationToken: ct))
            await using (var fileWriter = File.Create(tempPath))
            {
                var buffer = new byte[81920];
                long received = 0;
                long reportedMb = -1;
                int read;
                while ((read = await modelStream.ReadAsync(buffer, ct)) > 0)
                {
                    await fileWriter.WriteAsync(buffer.AsMemory(0, read), ct);
                    received += read;
                    var mb = received / (1024 * 1024);
                    if (mb == reportedMb) continue;
                    reportedMb = mb;
                    receivedMb?.Report(mb);
                }
            }
            File.Move(tempPath, modelPath, overwrite: true);
            return modelPath;
        }
        catch
        {
            try { File.Delete(tempPath); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            throw;
        }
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
