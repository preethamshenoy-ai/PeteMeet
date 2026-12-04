using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using QuietLog.Core.Audio;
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

public sealed class InvalidModelFileException(string message) : IOException(message);

public sealed class WhisperTranscriptionService
{
    private readonly string _modelsDir;
    private readonly ConcurrentDictionary<LocalModelProfile, ModelValidation> _validations = new();

    public WhisperTranscriptionService(string? modelsDirectory = null)
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        _modelsDir = Path.GetFullPath(modelsDirectory ?? Path.Combine(appData, "QuietLog", "Models"));
    }

    // These are the size and SHA-256 of each multilingual artifact published in ggerganov/whisper.cpp.
    private static ModelArtifact ArtifactFor(LocalModelProfile profile) => profile switch
    {
        LocalModelProfile.FastTiny => new(GgmlType.Tiny, 77691713, "BE07E048E1E599AD46341C8D2A135645097A538221678B7ACDD1B1919C6E1B21"),
        LocalModelProfile.AccurateSmall => new(GgmlType.Small, 487601967, "1BE3A9B2063867B937E64E2EC7483364A79917E157FA98C5D94B5C1FFFEA987B"),
        _ => new(GgmlType.Base, 147951465, "60ED5BC3DD14EEA856493D334349B405782DDCAF0028D4B5DF4088345FBA2EFE")
    };

    /// <summary>Download size shown in the model picker, used because the download stream has no length.</summary>
    public static int ApproximateSizeMb(LocalModelProfile profile) => profile switch
    {
        LocalModelProfile.FastTiny => 75,
        LocalModelProfile.AccurateSmall => 466,
        _ => 142
    };

    public static string ModelName(LocalModelProfile profile) => ArtifactFor(profile).Type.ToString();

    public string GetModelPath(LocalModelProfile profile)
        => Path.Combine(_modelsDir, $"ggml-{ModelName(profile).ToLowerInvariant()}.bin");

    public bool IsModelDownloaded(LocalModelProfile profile)
    {
        try
        {
            var path = GetModelPath(profile);
            var identity = GetIdentity(path);
            if (identity.Length != ArtifactFor(profile).Length) return false;
            if (_validations.TryGetValue(profile, out var validation) && validation.Identity == identity)
                return validation.IsValid;
            using var stream = File.OpenRead(path);
            Span<byte> magic = stackalloc byte[4];
            return stream.ReadAtLeast(magic, magic.Length, throwOnEndOfStream: false) == 4 && magic.SequenceEqual("lmgg"u8);
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    public async Task<bool> ValidateModelAsync(LocalModelProfile profile, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            var path = GetModelPath(profile);
            var identity = GetIdentity(path);
            var artifact = ArtifactFor(profile);
            if (identity.Length != artifact.Length) return false;
            if (_validations.TryGetValue(profile, out var validation) && validation.Identity == identity)
                return validation.IsValid;

            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            var hash = await SHA256.HashDataAsync(stream, ct).ConfigureAwait(false);
            var isValid = Convert.ToHexString(hash) == artifact.Sha256;
            if (GetIdentity(path) != identity) return false;
            _validations[profile] = new ModelValidation(identity, isValid);
            return isValid;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    /// <summary>
    /// Downloads the model once and reports progress in whole megabytes. A cancelled or failed
    /// download leaves no partial file behind, so the model never shows as ready by mistake.
    /// </summary>
    public async Task<string> DownloadModelAsync(
        LocalModelProfile profile,
        IProgress<long>? receivedMb = null,
        CancellationToken ct = default,
        bool force = false)
    {
        ct.ThrowIfCancellationRequested();
        var modelPath = GetModelPath(profile);
        if (!force && await ValidateModelAsync(profile, ct).ConfigureAwait(false)) return modelPath;

        Directory.CreateDirectory(_modelsDir);
        var artifact = ArtifactFor(profile);
        var tempPath = $"{modelPath}.{Guid.NewGuid():N}.downloading";
        try
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            long received = 0;
            using (var modelStream = await WhisperGgmlDownloader.GetGgmlModelAsync(artifact.Type, cancellationToken: ct).ConfigureAwait(false))
            await using (var fileWriter = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                81920, FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
                var buffer = new byte[81920];
                long reportedMb = -1;
                int read;
                while ((read = await modelStream.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    received += read;
                    if (received > artifact.Length) throw new InvalidModelFileException("The downloaded model was larger than expected.");
                    await fileWriter.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    hash.AppendData(buffer, 0, read);
                    var mb = received / (1024 * 1024);
                    if (mb == reportedMb) continue;
                    reportedMb = mb;
                    receivedMb?.Report(mb);
                }
                await fileWriter.FlushAsync(ct).ConfigureAwait(false);
            }

            ct.ThrowIfCancellationRequested();
            if (received != artifact.Length || Convert.ToHexString(hash.GetHashAndReset()) != artifact.Sha256)
                throw new InvalidModelFileException("The downloaded model did not pass verification.");
            File.Move(tempPath, modelPath, overwrite: true);
            _validations[profile] = new ModelValidation(GetIdentity(modelPath), true);
            return modelPath;
        }
        finally
        {
            try { File.Delete(tempPath); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    public Task<List<TranscriptSegment>> TranscribeWavAsync(
        string wav16kPath,
        string speakerLabel,
        string modelPath,
        string language = "auto",
        CancellationToken ct = default,
        TranscriptSpeaker speakerId = TranscriptSpeaker.Unspecified) => Task.Run(async () =>
    {
        foreach (var profile in Enum.GetValues<LocalModelProfile>())
        {
            if (!string.Equals(GetModelPath(profile), modelPath, StringComparison.OrdinalIgnoreCase)) continue;
            if (!await ValidateModelAsync(profile, ct).ConfigureAwait(false))
                throw new InvalidModelFileException("The speech model is missing or damaged. Download it again to continue.");
            break;
        }

        // Long silences make Whisper drop speech, mistime lines and invent text, so it transcribes
        // the track with those silences shortened, and the times are mapped back to the track.
        var results = new List<TranscriptSegment>();
        var track = CondensedTrack.Read(wav16kPath);
        if (track == null) return results;

        using var factory = WhisperFactory.FromPath(modelPath);
        var spokenLanguage = DetectSpokenLanguage(factory, track.Samples, language);
        using var processor = factory.CreateBuilder()
            .WithLanguage(spokenLanguage)
            .Build();

        await foreach (var seg in processor.ProcessAsync(track.Samples, ct).ConfigureAwait(false))
        {
            var text = seg.Text?.Trim();
            if (string.IsNullOrEmpty(text) || IsNonSpeechMarker(text)) continue;
            var (start, end) = track.ToTrackSpan(seg.Start, seg.End);
            results.Add(new TranscriptSegment(start, end, speakerLabel, text, SpeakerId: speakerId));
        }
        return results;
    }, ct);

    /// <summary>
    /// Whisper's "auto" setting detects the language once, from the first 30 seconds it is given,
    /// which can be silence or noise. Detect it instead from where the track first holds speech-level sound.
    /// </summary>
    private static string DetectSpokenLanguage(WhisperFactory factory, float[] samples, string language)
    {
        if (!string.Equals(language, "auto", StringComparison.OrdinalIgnoreCase)) return language;
        var window = LanguageDetectionWindow.Select(samples);
        if (window == null || window.Length == 0) return language;

        using var detector = factory.CreateBuilder().WithLanguage("auto").Build();
        var detected = detector.DetectLanguage(window);
        return string.IsNullOrWhiteSpace(detected) ? language : detected;
    }

    private static bool IsNonSpeechMarker(string text) => text.Equals("[BLANK_AUDIO]", StringComparison.OrdinalIgnoreCase) ||
        text.Equals("[NO_SPEECH]", StringComparison.OrdinalIgnoreCase) || text.Equals("<|nospeech|>", StringComparison.OrdinalIgnoreCase);

    private static ModelIdentity GetIdentity(string path)
    {
        var file = new FileInfo(path);
        return new ModelIdentity(file.Length, file.LastWriteTimeUtc);
    }

    private sealed record ModelArtifact(GgmlType Type, long Length, string Sha256);
    private readonly record struct ModelIdentity(long Length, DateTime LastWriteTimeUtc);
    private readonly record struct ModelValidation(ModelIdentity Identity, bool IsValid);
}
