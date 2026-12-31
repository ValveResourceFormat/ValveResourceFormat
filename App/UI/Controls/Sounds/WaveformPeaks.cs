namespace ValveResourceFormat.UI.Controls;

/// <summary>Lowest and highest samples of many short parts of a sound, for a <see cref="WaveformControl"/> of any width.</summary>
public sealed class WaveformPeaks
{
    /// <summary>Largest number of parts, which gives each bar several ones, also on a screen that is 8K wide.</summary>
    private const int LargestCount = 1 << 14;

    /// <summary>Loudest sample that still counts as silence.</summary>
    private const float Silence = 0.0001f;

    private readonly (float Lowest, float Highest)[] Parts;

    /// <summary>Loudest sample of the sound, which reaches the edge of the waveform.</summary>
    private readonly float Loudest;

    private WaveformPeaks((float Lowest, float Highest)[] parts)
    {
        Parts = parts;

        foreach (var (lowest, highest) in parts)
        {
            Loudest = Math.Max(Loudest, Math.Max(highest, -lowest));
        }
    }

    /// <summary>Finds the peaks over all channels together. Can be called on any thread.</summary>
    /// <param name="samples">Samples of all channels, frame after frame.</param>
    /// <param name="channels">Number of channels.</param>
    public static WaveformPeaks Create(ReadOnlySpan<float> samples, int channels)
    {
        var frameCount = samples.Length / channels;
        var parts = new (float, float)[Math.Min(frameCount, LargestCount)];

        for (var i = 0; i < parts.Length; i++)
        {
            var start = (int)((long)frameCount * i / parts.Length);
            var end = (int)((long)frameCount * (i + 1) / parts.Length);
            parts[i] = FindPeak(samples[(start * channels)..(end * channels)]);
        }

        return new WaveformPeaks(parts);
    }

    /// <summary>Finds the lowest sample below 0 and the highest one above. Both are 0 when there is none.</summary>
    private static (float Lowest, float Highest) FindPeak(ReadOnlySpan<float> samples)
    {
        var lowest = 0f;
        var highest = 0f;

        foreach (var sample in samples)
        {
            // False for a NaN of a damaged file
            if (sample < lowest)
            {
                lowest = sample;
            }

            if (sample > highest)
            {
                highest = sample;
            }
        }

        return (lowest, highest);
    }

    /// <summary>Gets the peak of a bar, relative to the loudest sample of the sound.</summary>
    /// <param name="bar">Index of the bar.</param>
    /// <param name="barCount">Number of bars that show the whole sound.</param>
    /// <returns>Lowest sample from -1 to 0 and highest one from 0 to 1.</returns>
    internal (float Lowest, float Highest) GetBar(int bar, int barCount)
    {
        if (Loudest < Silence)
        {
            return default;
        }

        var start = (int)((long)Parts.Length * bar / barCount);
        var end = (int)((long)Parts.Length * (bar + 1) / barCount);
        var (lowest, highest) = Parts[start];

        for (var i = start + 1; i < end; i++)
        {
            lowest = Math.Min(lowest, Parts[i].Lowest);
            highest = Math.Max(highest, Parts[i].Highest);
        }

        return (lowest / Loudest, highest / Loudest);
    }
}
