using NLayer;

namespace ValveResourceFormat.Renderer.Audio.Decoders;

/// <summary>
/// MP3 decoder built on NLayer's frame decoder (fully managed), fed by a <see cref="MpegFrameWalker"/>
/// straight over the file bytes. The frame decoder and the walker are kept per decode thread, so
/// steady-state decodes of files with one sample rate allocate nothing. Each frame decoder instance holds its own synthesis and
/// reservoir buffers (layer-III lookup tables are shared statics).
/// Honors Xing/LAME gapless info: leading encoder delay and trailing padding are trimmed.
/// </summary>
internal static class Mp3Decoder
{
    /// <summary>Samples that every decoder of layer III adds at the start.</summary>
    private const int DecoderDelay = 529;

    [ThreadStatic]
    private static MpegFrameWalker? cachedWalker;

    [ThreadStatic]
    private static MpegFrameDecoder? cachedDecoder;

    // Sample rate of the last file, 0 before the first one
    [ThreadStatic]
    private static int cachedSampleRate;

    public static void Prewarm()
    {
        cachedWalker ??= new MpegFrameWalker();
        cachedDecoder ??= new MpegFrameDecoder();
    }

    /// <summary>Decodes raw MP3 data, or returns false when no audio could be parsed.</summary>
    /// <param name="data">Buffer holding the MP3 file.</param>
    /// <param name="dataLength">Length of the MP3 file within <paramref name="data"/>.</param>
    /// <param name="sink">Receives the decoded samples.</param>
    /// <param name="truncated">Set when the decode hit damaged frames and may be missing samples.</param>
    public static bool Decode(byte[] data, int dataLength, IPcm16Sink sink, out bool truncated)
    {
        var walker = cachedWalker ??= new MpegFrameWalker();
        walker.SetData(data, dataLength);

        try
        {
            return DecodeFrames(walker, sink, out truncated);
        }
        finally
        {
            // Release the file, because the walker lives as long as the thread
            walker.SetData([], 0);
        }
    }

    private static bool DecodeFrames(MpegFrameWalker walker, IPcm16Sink sink, out bool truncated)
    {
        truncated = false;

        if (!walker.TryNextFrame())
        {
            return false;
        }

        var sampleRate = walker.SampleRate;
        var channels = walker.Channels;

        // Reset keeps the short block windows of the last sample rate
        if (cachedSampleRate != 0 && cachedSampleRate != sampleRate)
        {
            cachedDecoder = null;
        }

        cachedSampleRate = sampleRate;

        var decoder = cachedDecoder ??= new MpegFrameDecoder();
        decoder.Reset();

        // Gapless info: the Xing/Info tag frame carries the audio frame count and the encoder's
        // leading/trailing filler sample counts; the tag frame itself is not audio.
        long totalSamples = -1;
        long delaySamples = 0;

        if (walker.TryParseXing(out var frameCount, out var encoderDelay, out var encoderPadding))
        {
            // The header leaves out the delay of the decoder, which shifts the sound into the padding
            if (encoderDelay > 0)
            {
                encoderDelay += DecoderDelay;
                encoderPadding -= DecoderDelay;
            }

            totalSamples = (long)frameCount * walker.SampleCount * channels;
            delaySamples = (long)encoderDelay * channels;
            totalSamples -= (long)encoderPadding * channels;

            if (!walker.TryNextFrame())
            {
                return false;
            }
        }

        sink.SetFormat(channels, sampleRate, totalSamples > 0 ? totalSamples - delaySamples : -1);

        // 2304 floats covers the largest frame (1152 samples x 2 channels)
        var scratch = DecodeScratch.RentFloats(2304);
        var produced = 0L;
        var written = 0L;
        var failures = 0;

        while (true)
        {
            int decoded;

            try
            {
                decoded = decoder.DecodeFrame(walker, scratch, 0);
            }
            catch (Exception e) when (e is IndexOutOfRangeException or ArgumentException or System.IO.InvalidDataException or System.IO.EndOfStreamException)
            {
                // Skip the damaged frame so one bad spot doesn't lose the rest of the file, capped
                // for data damaged badly enough that skipping never gets back in sync
                if (++failures >= 16)
                {
                    break;
                }

                decoder.Reset();

                if (!walker.TryNextFrame())
                {
                    break;
                }

                continue;
            }

            if (decoded > 0)
            {
                // Emit the slice of this frame inside the [delay, total) gapless window
                var start = Math.Max(produced, delaySamples);
                var end = totalSamples > 0 ? Math.Min(produced + decoded, totalSamples) : produced + decoded;

                if (end > start)
                {
                    sink.Write(scratch.AsSpan((int)(start - produced), (int)(end - start)));
                    written += end - start;
                }

                produced += decoded;

                if (totalSamples > 0 && produced >= totalSamples)
                {
                    break;
                }
            }

            if (!walker.TryNextFrame())
            {
                break;
            }
        }

        truncated = failures > 0;
        return written > 0;
    }
}
