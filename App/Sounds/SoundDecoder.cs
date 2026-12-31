using System.IO;
using System.Threading;
using NAudio.Wave;
using NLayer.NAudioSupport;
using ValveResourceFormat.Renderer.Audio.Decoders;

namespace ValveResourceFormat.App.Sounds;

/// <summary>Decodes whole sound files. The caller keeps the stream.</summary>
internal static class SoundDecoder
{
    /// <summary>Number of frames to decode between two checks for a cancel.</summary>
    private const int ChunkFrames = 1 << 16;

    /// <summary>Collects samples whose number is known from the start.</summary>
    private sealed class SampleSink : IPcm16Sink
    {
        private int Length;

        public float[] Samples { get; private set; } = [];

        public void SetFormat(int channels, int sampleRate, long estimatedSourceSamples) => Samples = new float[estimatedSourceSamples];

        public void Write(ReadOnlySpan<float> samples)
        {
            samples.CopyTo(Samples.AsSpan(Length));
            Length += samples.Length;
        }
    }

    /// <summary>Decodes a WAV file with whole numbers, floating point numbers or MS ADPCM.</summary>
    /// <param name="stream">File with the header.</param>
    /// <param name="cancellationToken">Token that stops the decoder.</param>
    /// <exception cref="Exception">The file is damaged, or has another encoding.</exception>
    public static SoundSamples DecodeWav(Stream stream, CancellationToken cancellationToken)
    {
        using var reader = new WaveFileReader(stream);

        if (reader.WaveFormat.SampleRate <= 0)
        {
            throw new NotSupportedException($"Unsupported sample rate: {reader.WaveFormat.SampleRate}.");
        }

        return reader.WaveFormat.Encoding == WaveFormatEncoding.Adpcm
            ? DecodeAdpcm(reader)
            : ReadAll(reader, cancellationToken);
    }

    /// <summary>Decodes an MP3 file.</summary>
    /// <inheritdoc cref="DecodeWav"/>
    public static SoundSamples DecodeMp3(Stream stream, CancellationToken cancellationToken)
    {
        using var reader = new Mp3FileReaderBase(stream, static format => new Mp3FrameDecompressor(format));
        return ReadAll(reader, cancellationToken);
    }

    /// <summary>Decodes MS ADPCM, which NAudio can't do without a codec of Windows.</summary>
    private static SoundSamples DecodeAdpcm(WaveFileReader reader)
    {
        var format = reader.WaveFormat;
        var data = new byte[reader.Length];
        reader.ReadExactly(data);

        var sink = new SampleSink();

        if (!PcmDecoder.DecodeAdpcm(data, format.Channels, format.BlockAlign, format.SampleRate, sink))
        {
            throw new NotSupportedException($"Unsupported ADPCM layout: {format.Channels} channels, block align {format.BlockAlign}.");
        }

        return new SoundSamples(sink.Samples, format.Channels, format.SampleRate);
    }

    private static SoundSamples ReadAll(WaveStream stream, CancellationToken cancellationToken)
    {
        var format = stream.WaveFormat;
        var provider = stream.ToSampleProvider();

        // Only an estimate for an MP3 file
        var estimatedLength = checked((int)(stream.Length / stream.BlockAlign * format.Channels));
        var samples = new List<float>(estimatedLength);
        var chunk = new float[ChunkFrames * format.Channels];

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = provider.Read(chunk);

            if (count == 0)
            {
                return new SoundSamples([.. samples], format.Channels, format.SampleRate);
            }

            samples.AddRange(chunk.AsSpan(0, count));
        }
    }
}
