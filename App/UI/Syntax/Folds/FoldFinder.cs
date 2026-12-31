namespace ValveResourceFormat.UI.Syntax;

/// <summary>
/// Finds the blocks of a text that can fold, from the tokens in the order of the text.
/// A line with more openers than closers begins a block. The block ends in the line with the last closer.
/// </summary>
/// <param name="lineStarts">Index in the text of the first character of each line.</param>
internal abstract class FoldFinder(List<int> lineStarts)
{
    /// <summary>Number of open brackets that a closer is compared with. A closer without an opener among them doesn't count.</summary>
    private const int LongestSearch = 100;

    private const int NoBlock = -1;

    /// <param name="Kind">Number that the closer of the bracket has too.</param>
    /// <param name="Line">Line in which the block of the bracket begins.</param>
    /// <param name="Block">Index in <see cref="Folds"/>, or <see cref="NoBlock"/>.</param>
    private record struct OpenBracket(int Kind, int Line, int Block);

    /// <summary>
    /// Open brackets, of which the first <see cref="Depth"/> count.
    /// The rest stays until the end of the line, where another opener can continue the block.
    /// </summary>
    private OpenBracket[] Brackets = new OpenBracket[16];

    private int Depth;

    /// <summary>Value of <see cref="Depth"/> at the start of <see cref="Line"/>.</summary>
    private int LineDepth;

    /// <summary>Line of the last bracket.</summary>
    private int Line;

    /// <summary>Line of the last call of <see cref="GetLine"/>.</summary>
    private int LastLine;

    /// <summary>Last line of the block that ended last, or -1 before the first one.</summary>
    private int LastEnd = -1;

    public TextFolds Folds { get; } = new();

    /// <summary>Reads the next token.</summary>
    /// <param name="kind">Kind of the token.</param>
    /// <param name="start">Index of the first character in the text.</param>
    /// <param name="end">Index behind the last character.</param>
    public abstract void Read(TokenKind kind, int start, int end);

    /// <summary>Ends all blocks without a closer in the last line. Call after the last token.</summary>
    public void Finish()
    {
        FinishLine();

        for (var i = 0; i < Depth; i++)
        {
            if (Brackets[i].Block != NoBlock)
            {
                Folds.SetEnd(Brackets[i].Block, lineStarts.Count - 1);
            }
        }
    }

    /// <summary>Finds the line of a character, which must not be before the one in the last call.</summary>
    /// <param name="index">Index of the character in the text.</param>
    protected int GetLine(int index)
    {
        while (LastLine + 1 < lineStarts.Count && lineStarts[LastLine + 1] <= index)
        {
            LastLine++;
        }

        return LastLine;
    }

    /// <summary>Adds an opening bracket.</summary>
    /// <param name="kind">Number that the closer has too.</param>
    /// <param name="line">Line of the bracket.</param>
    /// <param name="startLine">Line in which the block begins, for a tag that began above.</param>
    protected void Open(int kind, int line, int startLine)
    {
        GoTo(line);

        if (Depth == Brackets.Length)
        {
            Array.Resize(ref Brackets, Depth * 2);
        }

        // Goes on with the block that the line has closed at the same depth, as in "} else {"
        Brackets[Depth] = Depth < LineDepth
            ? Brackets[Depth] with { Kind = kind }
            : new OpenBracket(kind, startLine, NoBlock);

        Depth++;
    }

    /// <summary>Closes the last open bracket of a kind, together with those behind that have no closer.</summary>
    protected void Close(int kind, int line)
    {
        GoTo(line);

        var lowest = Math.Max(Depth - LongestSearch, 0);
        var opener = Depth - 1;

        while (opener >= lowest && Brackets[opener].Kind != kind)
        {
            opener--;
        }

        if (opener < lowest)
        {
            return;
        }

        for (var i = opener + 1; i < Depth; i++)
        {
            Drop(ref Brackets[i]);
        }

        Depth = opener;
    }

    /// <summary>Makes the block of a bracket without a closer one that can't fold.</summary>
    private void Drop(ref OpenBracket bracket)
    {
        if (bracket.Block != NoBlock)
        {
            Folds.SetEnd(bracket.Block, bracket.Line);
            bracket.Block = NoBlock;
        }
    }

    private void GoTo(int line)
    {
        if (line != Line)
        {
            FinishLine();
            Line = line;
        }
    }

    /// <summary>Ends the blocks that <see cref="Line"/> has closed, or begins one.</summary>
    private void FinishLine()
    {
        for (var i = Depth; i < LineDepth; i++)
        {
            if (Brackets[i].Block != NoBlock)
            {
                Folds.SetEnd(Brackets[i].Block, Line);
                LastEnd = Line;
            }
        }

        if (Depth > LineDepth)
        {
            ref var first = ref Brackets[LineDepth];

            // A tag over several lines can begin in the last line of another block
            if (first.Line <= LastEnd)
            {
                first.Line = Line;
            }

            // Only one block can begin in a line
            if (first.Line > Folds.LastStart)
            {
                first.Block = Folds.Add(first.Line, FindBlockAround(LineDepth));
            }
        }

        LineDepth = Depth;
    }

    /// <summary>Finds the innermost block around a bracket, or <see cref="NoBlock"/>.</summary>
    private int FindBlockAround(int bracket)
    {
        for (var i = bracket - 1; i >= 0; i--)
        {
            if (Brackets[i].Block != NoBlock)
            {
                return Brackets[i].Block;
            }
        }

        return NoBlock;
    }
}
