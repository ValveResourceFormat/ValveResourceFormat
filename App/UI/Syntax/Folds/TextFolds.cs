using System.Threading;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.UI.Syntax;

/// <summary>
/// Blocks of a text that can fold, in the order of their first lines. A block lies completely inside or outside of any other one.
/// One thread adds blocks while others read.
/// </summary>
internal sealed class TextFolds
{
    /// <summary>End of a block whose last line is not found yet.</summary>
    private const int Unknown = -1;

    /// <param name="Start">Index of the first line.</param>
    /// <param name="End">Index of the last line, <see cref="Unknown"/>, or the first line for a block that can't fold.</param>
    /// <param name="Parent">Index of the innermost block around, or -1.</param>
    private record struct Block(int Start, int End, int Parent);

    private Block[] Blocks = [];

    /// <summary>Number of <see cref="Blocks"/> that readers may use.</summary>
    private int Count;

    /// <summary>First line of the last block, or -1 without any.</summary>
    public int LastStart => Count == 0 ? -1 : Blocks[Count - 1].Start;

    /// <summary>Adds a block that begins below <see cref="LastStart"/>.</summary>
    /// <param name="start">Index of the first line.</param>
    /// <param name="parent">Index of the innermost block around, or -1.</param>
    /// <returns>Index of the block for <see cref="SetEnd"/>.</returns>
    public int Add(int start, int parent)
    {
        var index = Count;

        if (index == Blocks.Length)
        {
            var larger = new Block[Math.Max(index * 2, 16)];
            Blocks.CopyTo(larger, 0);
            Volatile.Write(ref Blocks, larger);
        }

        Blocks[index] = new Block(start, Unknown, parent);
        Volatile.Write(ref Count, index + 1);
        return index;
    }

    /// <summary>Sets the last line of a block. The first line makes a block that can't fold.</summary>
    public void SetEnd(int index, int line) => Blocks[index].End = line;

    /// <summary>Finds the block that begins in a line, or null.</summary>
    public TextFold? Find(int line)
    {
        var blocks = GetBlocks();
        var index = blocks.FindLast(line, static block => block.Start);

        if (index < 0 || blocks[index].Start != line || blocks[index].End <= line)
        {
            return null;
        }

        return new TextFold(line, blocks[index].End);
    }

    /// <summary>Finds the innermost block that contains a line, or null.</summary>
    public TextFold? FindAround(int line)
    {
        var blocks = GetBlocks();
        var index = blocks.FindLast(line, static block => block.Start);

        while (index >= 0)
        {
            var block = blocks[index];

            if (block.End >= line && block.End > block.Start)
            {
                return new TextFold(block.Start, block.End);
            }

            // Only the lexer knows yet whether an open block ends before the line
            if (block.End == Unknown)
            {
                return null;
            }

            index = block.Parent;
        }

        return null;
    }

    private ReadOnlySpan<Block> GetBlocks()
    {
        // The count first, because the array never gets shorter
        var count = Volatile.Read(ref Count);
        return Volatile.Read(ref Blocks).AsSpan(0, count);
    }
}
