using System.Text;
using System.Threading;
using ValveResourceFormat.UI.Syntax;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.App.Files;

/// <summary>Decodes the bytes of files and blocks that count as text.</summary>
internal static class TextDecoder
{
    /// <summary>Number of bytes to decode between two checks for a cancel.</summary>
    private const int ChunkSize = 1 << 20;

    /// <summary>Encodings with a byte order mark. UTF-32 comes first, because the little-endian mark starts with that of UTF-16.</summary>
    private static readonly Encoding[] MarkedEncodings =
        [Encoding.UTF32, new UTF32Encoding(bigEndian: true, byteOrderMark: true), Encoding.Unicode, Encoding.BigEndianUnicode, Encoding.UTF8];

    /// <summary>Decodes bytes that count as text, and finds the lines.</summary>
    /// <returns>Document, or null for an empty text and for other bytes.</returns>
    public static TextDocument? CreateDocument(ReadOnlySpan<byte> bytes, CancellationToken cancellationToken)
    {
        var text = Decode(bytes, cancellationToken);

        if (text == null || text.Length == 0)
        {
            return null;
        }

        return new TextDocument(new TextBlock(text, SyntaxLanguage.KeyValues, cancellationToken));
    }

    /// <summary>Decodes bytes with a byte order mark, or as UTF-8 when only the end has null bytes.</summary>
    /// <returns>Text without the byte order mark, or null for other bytes.</returns>
    public static char[]? Decode(ReadOnlySpan<byte> bytes, CancellationToken cancellationToken)
    {
        foreach (var encoding in MarkedEncodings)
        {
            if (bytes.StartsWith(encoding.Preamble))
            {
                return Decode(encoding, bytes[encoding.Preamble.Length..], cancellationToken);
            }
        }

        var text = bytes.TrimEnd((byte)0);
        return text.Contains((byte)0) ? null : Decode(Encoding.UTF8, text, cancellationToken);
    }

    /// <summary>Decodes a text that can be longer than a string.</summary>
    private static char[] Decode(Encoding encoding, ReadOnlySpan<byte> bytes, CancellationToken cancellationToken)
    {
        var text = new char[encoding.GetCharCount(bytes)];
        var decoder = encoding.GetDecoder();
        var length = 0;

        while (!bytes.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var chunk = bytes[..Math.Min(bytes.Length, ChunkSize)];
            bytes = bytes[chunk.Length..];
            length += decoder.GetChars(chunk, text.AsSpan(length), flush: bytes.IsEmpty);
        }

        return text;
    }
}
