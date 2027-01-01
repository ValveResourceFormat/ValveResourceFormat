using System.IO;
using System.Threading;

namespace ValveResourceFormat.App.Files;

/// <summary>Reads whole files into memory.</summary>
internal static class FileBytes
{
    /// <summary>Number of bytes to read between two checks for a cancel.</summary>
    private const int ChunkSize = 1 << 20;

    /// <summary>Reads the length that the file has at the start, also when it grows meanwhile.</summary>
    /// <param name="stream">File with at most <see cref="Array.MaxLength"/> bytes.</param>
    /// <param name="cancellationToken">Token that stops the read.</param>
    /// <exception cref="EndOfStreamException">The file got shorter meanwhile.</exception>
    public static byte[] Read(Stream stream, CancellationToken cancellationToken)
    {
        var input = new byte[stream.Length];
        var length = 0;

        while (length < input.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var chunkSize = Math.Min(input.Length - length, ChunkSize);
            stream.ReadExactly(input, length, chunkSize);
            length += chunkSize;
        }

        return input;
    }
}
