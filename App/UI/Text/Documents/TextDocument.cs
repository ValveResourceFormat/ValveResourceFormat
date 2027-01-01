using System.Linq;
using System.Threading;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Syntax;

namespace ValveResourceFormat.UI.Text;

/// <summary>
/// Text that a text viewer shows, as a list of blocks that never change. A file is a single block.
/// Can be created on any thread, and belongs to the UI thread once a control shows the text.
/// </summary>
public sealed class TextDocument
{
    private readonly List<TextBlock> Blocks = [];

    /// <summary>Index of the first line of each block.</summary>
    private readonly List<int> FirstLines = [];

    internal int LineCount { get; private set; }

    /// <summary>Number of cells in the widest line.</summary>
    internal long WidestLine { get; private set; }

    /// <summary>Place behind the last character.</summary>
    internal TextPlace End => GetLineEnd(LineCount - 1);

    public TextDocument(TextBlock block)
    {
        Add(block);
    }

    /// <summary>Adds the lines of a block below the last line.</summary>
    public void Add(TextBlock block)
    {
        Blocks.Add(block);
        FirstLines.Add(LineCount);
        LineCount += block.LineCount;
        WidestLine = Math.Max(WidestLine, block.WidestLine);
    }

    /// <summary>Creates a text with the current blocks, for a job that reads while others are added.</summary>
    internal TextDocument Copy()
    {
        var copy = new TextDocument(Blocks[0]);

        for (var i = 1; i < Blocks.Count; i++)
        {
            copy.Add(Blocks[i]);
        }

        return copy;
    }

    /// <summary>Finds the lines that fold into a line, or null. The search in the background can still come to the line.</summary>
    internal TextFold? GetFold(int line)
    {
        var block = FindBlock(line);
        return Move(Blocks[block].Folds?.Find(line - FirstLines[block]), block);
    }

    /// <summary>Finds the innermost lines around a line that can fold, or null.</summary>
    internal TextFold? GetFoldAround(int line)
    {
        var block = FindBlock(line);
        return Move(Blocks[block].Folds?.FindAround(line - FirstLines[block]), block);
    }

    /// <summary>Converts the lines of a block to those of the document.</summary>
    private TextFold? Move(TextFold? fold, int block)
        => fold is { } lines ? new TextFold(lines.Start + FirstLines[block], lines.End + FirstLines[block]) : null;

    /// <summary>Whether <see cref="FindBrackets"/> can find any in a line.</summary>
    internal bool HasBrackets(int line) => Blocks[FindBlock(line)].Language != null;

    /// <summary>Finds a pair of brackets that belongs to a caret, or null.</summary>
    /// <param name="caret">Place of the caret.</param>
    /// <param name="pair">Index in <see cref="SyntaxLanguage.Brackets"/>.</param>
    /// <param name="cancellationToken">Token that stops the search.</param>
    /// <returns>Places before the opener and before the closer.</returns>
    internal (TextPlace Opener, TextPlace Closer)? FindBrackets(TextPlace caret, int pair, CancellationToken cancellationToken)
    {
        var index = FindBlock(caret.Line);
        var block = Blocks[index];

        if (block.Language == null || BracketMatcher.Find(block, GetIndex(caret, index), block.Language.Brackets[pair], cancellationToken) is not { } match)
        {
            return null;
        }

        return (GetPlace(match.Opener, index), GetPlace(match.Closer, index));
    }

    /// <summary>Lists the checkpoints of all blocks that are not complete.</summary>
    internal LexerStates[] GetIncompleteStates() => [.. Blocks.Select(static block => block.States).OfType<LexerStates>().Where(static states => !states.IsComplete)];

    internal DocumentLine GetLine(int line)
    {
        var block = FindBlock(line);
        return new DocumentLine(Blocks[block], line - FirstLines[block]);
    }

    /// <summary>Gets the place behind the last character of a line.</summary>
    internal TextPlace GetLineEnd(int line) => new(line, GetLine(line).Text.Length);

    private int FindBlock(int line) => FirstLines.FindLast(line);

    /// <summary>
    /// Gets the text between two places, with the tabs and line breaks of the source.
    /// Copies nothing, so that a job can join the parts of a long text with line breaks.
    /// </summary>
    /// <returns>Part of each block.</returns>
    internal ReadOnlyMemory<char>[] GetText(TextPlace start, TextPlace end)
    {
        var first = FindBlock(start.Line);
        var last = FindBlock(end.Line);
        var parts = new ReadOnlyMemory<char>[last - first + 1];

        for (var i = first; i <= last; i++)
        {
            var block = Blocks[i];
            var partStart = i == first ? GetIndex(start, i) : 0;
            var partEnd = i == last ? GetIndex(end, i) : block.Text.Length;
            parts[i - first] = block.Characters[partStart..partEnd];
        }

        return parts;
    }

    /// <summary>Gets the index of a place in the text of a block.</summary>
    private int GetIndex(TextPlace place, int block) => Blocks[block].GetLineStart(place.Line - FirstLines[block]) + place.Column;

    /// <summary>Gets the place of an index in the text of a block.</summary>
    private TextPlace GetPlace(int index, int block)
    {
        var line = Blocks[block].FindLine(index);
        return new TextPlace(line + FirstLines[block], index - Blocks[block].GetLineStart(line));
    }
}
