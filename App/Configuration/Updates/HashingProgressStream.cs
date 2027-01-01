using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace ValveResourceFormat.App.Configuration;

/// <summary>
/// Hashes and counts bytes as they are written, so the file is verified and progress reported
/// without reading it back.
/// </summary>
/// <param name="inner">Stream that gets the bytes, and is disposed with this one.</param>
/// <param name="onProgress">Callback for the number of bytes so far, or null for none.</param>
internal sealed class HashingProgressStream(Stream inner, Action<long>? onProgress = null) : Stream
{
    private readonly IncrementalHash Hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

    public long BytesWritten { get; private set; }

    /// <summary>Gets the SHA256 hash of all written bytes in lowercase hexadecimal digits. Call once, after the last write.</summary>
    public string GetHash() => Convert.ToHexStringLower(Hash.GetHashAndReset());

    public override bool CanRead => false;
    public override bool CanSeek => false;
    public override bool CanWrite => true;
    public override long Length => inner.Length;
    public override long Position { get => BytesWritten; set => throw new NotSupportedException(); }

    public override void Flush() => inner.Flush();
    public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        inner.Write(buffer);
        Advance(buffer);
    }

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
        => WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        await inner.WriteAsync(buffer, cancellationToken);
        Advance(buffer.Span);
    }

    private void Advance(ReadOnlySpan<byte> buffer)
    {
        Hash.AppendData(buffer);
        BytesWritten += buffer.Length;
        onProgress?.Invoke(BytesWritten);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Hash.Dispose();
            inner.Dispose();
        }

        base.Dispose(disposing);
    }
}
