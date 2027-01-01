using System.IO;
using System.Threading;
using SDL;
using static SDL.SDL3;

namespace ValveResourceFormat.App.Platform;

/// <summary>Decodes WAV files with SDL on any thread. Needs no subsystem and no device.</summary>
internal static unsafe class SdlWavDecoder
{
    /// <summary>Number of samples to convert between two checks for a cancel.</summary>
    private const int ChunkSamples = 1 << 16;

    /// <summary>Decodes a whole file.</summary>
    /// <param name="file">Content of the file.</param>
    /// <param name="channels">Number of channels.</param>
    /// <param name="sampleRate">Sample rate in hertz.</param>
    /// <param name="cancellationToken">Token that stops the decoder.</param>
    /// <returns>Samples of all channels, frame after frame, from -1 to 1.</returns>
    /// <exception cref="InvalidDataException">The file is damaged, or has an unknown encoding.</exception>
    public static float[] Decode(ReadOnlySpan<byte> file, out int channels, out int sampleRate, CancellationToken cancellationToken)
    {
        SDL_AudioSpec format;
        byte* data;
        uint size;

        fixed (byte* fileData = file)
        {
            var io = SDL_IOFromConstMem((nint)fileData, (nuint)file.Length);
            ThrowOnError(SDL_LoadWAV_IO(io, closeio: true, &format, &data, &size));
        }

        channels = format.channels;
        sampleRate = format.freq;

        try
        {
            return ConvertToFloat(format, data, size, cancellationToken);
        }
        finally
        {
            SDL_free(data);
        }
    }

    /// <summary>Converts in chunks, because SDL takes and returns at most 2 GB at once.</summary>
    private static float[] ConvertToFloat(SDL_AudioSpec format, byte* data, uint size, CancellationToken cancellationToken)
    {
        // SDL refuses more than 8 channels, and a change of the sample format doesn't depend on them
        var source = format with { channels = 1 };
        var target = source with { format = SDL_AUDIO_F32 };
        var stream = SDL_CreateAudioStream(&source, &target);
        ThrowOnError(stream != null);

        try
        {
            var sampleSize = SDL_AUDIO_BYTESIZE(format.format);
            var samples = new float[size / sampleSize];
            var rest = samples.AsSpan();

            while (rest.Length > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var chunk = rest[..Math.Min(rest.Length, ChunkSamples)];
                var chunkSize = chunk.Length * sampleSize;
                var floatSize = chunk.Length * sizeof(float);

                fixed (float* floats = chunk)
                {
                    ThrowOnError(SDL_PutAudioStreamData(stream, (nint)data, chunkSize));
                    ThrowOnError(SDL_GetAudioStreamData(stream, (nint)floats, floatSize) == floatSize);
                }

                data += chunkSize;
                rest = rest[chunk.Length..];
            }

            return samples;
        }
        finally
        {
            SDL_DestroyAudioStream(stream);
        }
    }

    private static void ThrowOnError(bool succeeded)
    {
        if (!succeeded)
        {
            throw new InvalidDataException(SDL_GetError());
        }
    }
}
