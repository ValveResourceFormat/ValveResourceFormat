using ValveResourceFormat.UI.Controls;

namespace ValveResourceFormat.App.Sounds;

/// <summary>Decoded sound. A frame has one sample for each channel.</summary>
/// <param name="Values">Samples of all channels, frame after frame, from -1 to 1.</param>
/// <param name="Channels">Number of channels.</param>
/// <param name="SampleRate">Sample rate in hertz.</param>
internal sealed record SoundSamples(float[] Values, int Channels, int SampleRate)
{
    public int FrameCount { get; } = Values.Length / Channels;

    /// <summary>Waveform of the whole sound.</summary>
    public WaveformPeaks Peaks { get; } = WaveformPeaks.Create(Values, Channels);

    /// <summary>Loop start marker of the file as a frame, or a negative number for a sound that doesn't loop.</summary>
    public int LoopStart { get; init; } = -1;

    /// <summary>Loop end marker of the file as an exclusive frame, or 0 for the end of the sound. Can be behind the end.</summary>
    public int LoopEnd { get; init; }

    /// <summary>Whether the sound loops by itself.</summary>
    public bool HasLoop => LoopStart >= 0 && LoopStart < LoopLimit;

    /// <summary>Exclusive end of the loop, inside of the sound.</summary>
    private int LoopLimit => LoopEnd > 0 ? Math.Min(LoopEnd, FrameCount) : FrameCount;

    /// <summary>Frames that repeat, which are all without valid markers. The end is exclusive.</summary>
    public (int Start, int End) Loop => HasLoop ? (LoopStart, LoopLimit) : (0, FrameCount);
}
