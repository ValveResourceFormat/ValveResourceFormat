using System.IO;
using System.Threading;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.Renderer.Audio.Decoders;

namespace ValveResourceFormat.App.Sounds;

/// <summary>Decodes whole sound files. The caller keeps the stream.</summary>
internal static class SoundDecoder
{
    /// <summary>Collects the samples of an MP3 file.</summary>
    /// <param name="cancellationToken">Token that stops the decoder.</param>
    private sealed class SampleSink(CancellationToken cancellationToken) : IPcm16Sink
    {
        public List<float> Samples { get; } = [];

        public int Channels { get; private set; }

        public int SampleRate { get; private set; }

        public void SetFormat(int channels, int sampleRate, long estimatedSourceSamples)
        {
            Channels = channels;
            SampleRate = sampleRate;
        }

        public void Write(ReadOnlySpan<float> samples)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Samples.AddRange(samples);
        }
    }

    /// <summary>Decodes a WAV file in any encoding that SDL knows.</summary>
    /// <param name="stream">File with the header.</param>
    /// <param name="cancellationToken">Token that stops the decoder.</param>
    /// <exception cref="InvalidDataException">The file is damaged, or has another encoding.</exception>
    public static SoundSamples DecodeWav(Stream stream, CancellationToken cancellationToken)
    {
        var samples = SdlWavDecoder.Decode(FileBytes.Read(stream, cancellationToken), out var channels, out var sampleRate, cancellationToken);
        return new SoundSamples(samples, channels, sampleRate);
    }

    /// <summary>Decodes an MP3 file without the delay and padding of the encoder. Skips damaged frames, and stops after too many.</summary>
    /// <param name="stream">File with the frames.</param>
    /// <param name="cancellationToken">Token that stops the decoder.</param>
    /// <exception cref="InvalidDataException">The file has no sound.</exception>
    public static SoundSamples DecodeMp3(Stream stream, CancellationToken cancellationToken)
    {
        var data = FileBytes.Read(stream, cancellationToken);
        var sink = new SampleSink(cancellationToken);

        if (!Mp3Decoder.Decode(data, data.Length, sink, out _))
        {
            throw new InvalidDataException("Invalid MP3 file - no MP3 Frames Detected");
        }

        return new SoundSamples([.. sink.Samples], sink.Channels, sink.SampleRate);
    }
}
