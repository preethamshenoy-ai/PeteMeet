using System;
using System.Linq;
using QuietLog.Core.Audio;
using Xunit;

namespace QuietLog.Tests;

public sealed class LanguageDetectionWindowTests
{
    private const int Rate = SpeechTrackWriter.TargetSampleRate;

    [Fact]
    public void Select_StartsJustBeforeTheFirstSpeechLevelSound()
    {
        // The half second of silence a condensed track keeps, then room noise, then speech at 5.5 s.
        var samples = new float[Rate / 2].Concat(Tone(5, 0.003f)).Concat(Tone(2, 0.5f)).ToArray();

        var window = LanguageDetectionWindow.Select(samples);

        Assert.NotNull(window);
        Assert.Equal(Rate * 9 / 4, window.Length); // 0.25 s lead-in, then the 2 s of speech
        Assert.True(window[..(Rate / 4)].Max(Math.Abs) < 0.01f);
        Assert.True(window[(Rate / 4)..(Rate / 2)].Max(Math.Abs) > 0.3f);
    }

    [Fact]
    public void Select_StopsAtThirtySecondsWhenSpeechStartsImmediately()
    {
        var window = LanguageDetectionWindow.Select(Tone(35, 0.5f));

        Assert.NotNull(window);
        Assert.Equal(Rate * 30, window.Length);
        Assert.True(window[..(Rate / 10)].Max(Math.Abs) > 0.3f);
    }

    [Fact]
    public void Select_UsesTheLoudestPartWhenTheTrackIsQuietThroughout()
    {
        // Everything stays below the speech threshold; the 0.5 s burst at 13 s is the loudest part.
        var samples = new float[Rate * 10].Concat(Tone(3, 0.003f)).Concat(Tone(0.5, 0.008f)).Concat(Tone(3, 0.003f)).ToArray();

        var window = LanguageDetectionWindow.Select(samples);

        Assert.NotNull(window);
        var start = samples.Length - window.Length;
        Assert.InRange(start, Rate * 13 - Rate / 4, Rate * 13 + Rate / 2 - Rate / 4);
    }

    [Fact]
    public void Select_ReturnsNullForSilence()
    {
        Assert.Null(LanguageDetectionWindow.Select(new float[Rate * 5]));
        Assert.Null(LanguageDetectionWindow.Select([]));
    }

    private static float[] Tone(double seconds, float amplitude) =>
        Enumerable.Range(0, (int)(Rate * seconds))
            .Select(i => (float)(amplitude * Math.Sin(2 * Math.PI * 440 * i / Rate)))
            .ToArray();
}
