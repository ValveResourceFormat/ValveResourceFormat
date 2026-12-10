using System.Runtime.CompilerServices;
using System.Threading;

namespace ValveResourceFormat.Renderer.Buffers;

/// <summary>
/// Tracks which blocks of a CPU copy of a storage buffer changed since the last upload, so only those are uploaded.
/// Marking is safe from several threads at once.
/// </summary>
internal sealed class DirtyBlocks
{
    // 256 elements per block
    private const int BlockShift = 8;

    private ulong[] bits = [];

    /// <summary>Grows the tracker to cover a buffer of <paramref name="elementCount"/> elements, keeping the marks.</summary>
    public void EnsureCapacity(int elementCount)
    {
        var words = MathUtils.DivideRoundUp(MathUtils.DivideRoundUp(elementCount, 1 << BlockShift), 64);

        if (bits.Length < words)
        {
            Array.Resize(ref bits, words);
        }
    }

    /// <summary>Clears every mark, for when the whole buffer was uploaded.</summary>
    public void Clear() => Array.Clear(bits);

    /// <summary>Marks the element at <paramref name="index"/> as changed.</summary>
    public void Mark(int index)
    {
        var block = index >> BlockShift;
        ref var word = ref bits[block >> 6];
        var mask = 1UL << (block & 63);

        if ((Volatile.Read(ref word) & mask) == 0)
        {
            Interlocked.Or(ref word, mask);
        }
    }

    /// <summary>Marks <paramref name="count"/> elements from <paramref name="start"/> on as changed.</summary>
    public void MarkRange(int start, int count)
    {
        var last = (start + count - 1) >> BlockShift;

        for (var block = start >> BlockShift; block <= last; block++)
        {
            Mark(block << BlockShift);
        }
    }

    /// <summary>Uploads each run of changed blocks of <paramref name="data"/> and clears the marks.</summary>
    public void Upload<T>(StorageBuffer buffer, ReadOnlySpan<T> data) where T : unmanaged
    {
        var blockCount = MathUtils.DivideRoundUp(data.Length, 1 << BlockShift);
        var runStart = -1;

        for (var wordIndex = 0; wordIndex < bits.Length; wordIndex++)
        {
            var word = bits[wordIndex];
            bits[wordIndex] = 0;

            for (var bit = 0; bit < 64; bit++)
            {
                var block = (wordIndex << 6) + bit;
                var dirty = (word & (1UL << bit)) != 0 && block < blockCount;

                if (dirty && runStart < 0)
                {
                    runStart = block;
                }
                else if (!dirty && runStart >= 0)
                {
                    UploadBlocks(buffer, data, runStart, block);
                    runStart = -1;
                }

                // Skip the rest of a word once it holds nothing more to start or end
                if (runStart < 0 && (word >> bit) <= 1)
                {
                    break;
                }
            }
        }

        if (runStart >= 0)
        {
            UploadBlocks(buffer, data, runStart, blockCount);
        }
    }

    private static void UploadBlocks<T>(StorageBuffer buffer, ReadOnlySpan<T> data, int firstBlock, int endBlock) where T : unmanaged
    {
        var start = firstBlock << BlockShift;
        var end = Math.Min(endBlock << BlockShift, data.Length);

        buffer.Update(data[start..end], start * Unsafe.SizeOf<T>());
    }
}
