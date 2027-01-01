using System.Globalization;
using System.IO;
using System.Threading;

namespace ValveResourceFormat.App.Files;

/// <summary>Reads whole files into memory.</summary>
internal static class FileBytes
{
    /// <summary>Number of bytes to read between two checks for a cancel.</summary>
    private const int ChunkSize = 1 << 20;

    /// <summary>Reads the length that the file has at the start, also when it grows meanwhile.</summary>
    /// <param name="stream">File to read.</param>
    /// <param name="cancellationToken">Token that stops the read.</param>
    /// <exception cref="EndOfStreamException">The file got shorter meanwhile.</exception>
    /// <exception cref="IOException">The file doesn't fit into an array.</exception>
    public static byte[] Read(Stream stream, CancellationToken cancellationToken)
    {
        if (stream.Length > Array.MaxLength)
        {
            throw new IOException(string.Create(CultureInfo.InvariantCulture, $"The file is {stream.Length:N0} bytes, which is too large to display."));
        }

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
