using System.Diagnostics;

namespace ValveResourceFormat.Renderer.Utils;

/// <summary>
/// Hands out runs of consecutive indices that stay put until freed. Freed runs are reused first fit and merge
/// with their neighbours, and the range only grows when none fits.
/// </summary>
internal sealed class RangeAllocator
{
    // Free runs ordered by start, none touching another or the end
    private readonly List<(int Start, int Length)> free = [];
    private readonly Dictionary<int, int> lengths = [];

    /// <summary>Gets one past the last index handed out.</summary>
    public int End { get; private set; }

    /// <summary>Frees everything, and starts handing out indices from <paramref name="firstIndex"/>.</summary>
    public void Reset(int firstIndex)
    {
        free.Clear();
        lengths.Clear();
        End = firstIndex;
    }

    /// <summary>Takes a run of <paramref name="length"/> indices and returns its first.</summary>
    public int Allocate(int length)
    {
        Debug.Assert(length > 0);

        for (var i = 0; i < free.Count; i++)
        {
            var (start, freeLength) = free[i];

            if (freeLength < length)
            {
                continue;
            }

            if (freeLength == length)
            {
                free.RemoveAt(i);
            }
            else
            {
                free[i] = (start + length, freeLength - length);
            }

            lengths[start] = length;
            return start;
        }

        var end = End;
        End += length;
        lengths[end] = length;
        return end;
    }

    /// <summary>Returns the run starting at <paramref name="start"/>.</summary>
    public void Free(int start)
    {
        if (!lengths.Remove(start, out var length))
        {
            throw new InvalidOperationException($"No run starts at {start}");
        }

        var index = 0;

        while (index < free.Count && free[index].Start < start)
        {
            index++;
        }

        // Merge with the free runs on either side
        if (index > 0 && free[index - 1].Start + free[index - 1].Length == start)
        {
            index--;
            start = free[index].Start;
            length += free[index].Length;
            free.RemoveAt(index);
        }

        if (index < free.Count && start + length == free[index].Start)
        {
            length += free[index].Length;
            free.RemoveAt(index);
        }

        if (start + length == End)
        {
            End = start;
            return;
        }

        free.Insert(index, (start, length));
    }
}
