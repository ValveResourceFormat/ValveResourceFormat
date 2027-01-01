using System.Runtime.InteropServices;
using System.Threading;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Syntax;

namespace ValveResourceFormat.UI.Text;

/// <summary>Whole lines of a <see cref="TextDocument"/>, which never change. Can be created and read on any thread.</summary>
public sealed class TextBlock
{
    /// <summary>Smallest number of characters in a <see cref="LinePart"/>. A place in a line is found by reading at most twice as many.</summary>
    private const int PartLength = 512;

    /// <summary>Number of characters at the start whose checkpoints are found together with the lines.</summary>
    private const int ReadAtOnce = 1024 * 1024;

    /// <summary>Index of the first character of each line.</summary>
    private readonly List<int> LineStarts = [0];

    /// <summary>All parts but the first one of each line that is longer than <see cref="PartLength"/>, in the order of the text.</summary>
    private readonly List<LinePart> Parts = [];

    /// <summary>Tokens that came with the text, in ascending order and without overlap.</summary>
    private readonly TextToken[] Tokens = [];

    internal ReadOnlyMemory<char> Characters { get; }

    /// <summary>Checkpoints of the lexer, or null for a text without a language.</summary>
    internal LexerStates? States { get; }

    /// <summary>Language that knows the brackets, or null for a text without any.</summary>
    internal SyntaxLanguage? Language { get; }

    /// <summary>Blocks of lines that can fold, or null for a text without any.</summary>
    internal TextFolds? Folds { get; }

    internal ReadOnlySpan<char> Text => Characters.Span;

    internal int LineCount => LineStarts.Count;

    /// <summary>Number of cells in the widest line.</summary>
    internal long WidestLine { get; }

    /// <summary>Finds the lines of a text that comes with its colors.</summary>
    /// <param name="text">Text whose lines end with <c>\r\n</c>, <c>\n</c> or <c>\r</c>.</param>
    /// <param name="tokens">Colored parts of the text in ascending order, which must not overlap.</param>
    /// <param name="language">Language whose brackets fold.</param>
    /// <param name="cancellationToken">Token that stops the search.</param>
    public TextBlock(ReadOnlyMemory<char> text, TextToken[] tokens, SyntaxLanguage language, CancellationToken cancellationToken = default) : this(text, cancellationToken: cancellationToken)
    {
        Tokens = tokens;
        Language = language;

        var finder = language.CreateFoldFinder(text, LineStarts);
        var reader = ReadTokens(line: 0, column: 0);

        while (reader.MoveNext())
        {
            finder.Read(reader.Kind, reader.Start, reader.End);
        }

        finder.Finish();
        Folds = finder.Folds;
    }

    /// <summary>Finds the lines of a text with given colors and parts. Each part with several lines can fold into the first one.</summary>
    /// <param name="text">Text whose lines end with <c>\r\n</c>, <c>\n</c> or <c>\r</c>.</param>
    /// <param name="tokens">Colored parts of the text in ascending order, which must not overlap.</param>
    /// <param name="partStarts">Index of the first character of each part in ascending order, always at the start of a line.</param>
    public TextBlock(ReadOnlyMemory<char> text, TextToken[] tokens, int[] partStarts) : this(text)
    {
        Tokens = tokens;
        Folds = new TextFolds();

        for (var i = 0; i < partStarts.Length; i++)
        {
            var firstLine = FindLine(partStarts[i]);
            var nextLine = i + 1 < partStarts.Length ? FindLine(partStarts[i + 1]) : LineCount;

            if (nextLine - firstLine > 1)
            {
                Folds.SetEnd(Folds.Add(firstLine, parent: -1), nextLine - 1);
            }
        }
    }

    /// <summary>Finds the lines of a text. An empty text is one empty line.</summary>
    /// <param name="text">Text whose lines end with <c>\r\n</c>, <c>\n</c> or <c>\r</c>.</param>
    /// <param name="language">Language that colors the text, or null for a single color.</param>
    /// <param name="cancellationToken">Token that stops the search.</param>
    public TextBlock(ReadOnlyMemory<char> text, SyntaxLanguage? language = null, CancellationToken cancellationToken = default)
    {
        Characters = text;

        var start = 0;
        int length;

        do
        {
            cancellationToken.ThrowIfCancellationRequested();

            var rest = Text[start..];
            length = rest.IndexOfAny('\r', '\n');

            var line = length < 0 ? rest : rest[..length];
            WidestLine = Math.Max(WidestLine, Measure(line, start, cancellationToken));

            if (length >= 0)
            {
                var breakLength = rest[length..].StartsWith("\r\n") ? 2 : 1;
                start += length + breakLength;
                LineStarts.Add(start);
            }
        }
        while (length >= 0);

        if (language != null)
        {
            Language = language;
            States = new LexerStates(language, text, LineStarts);
            Folds = States.Folds;
            States.FindNext(ReadAtOnce, cancellationToken);
        }
    }

    /// <summary>Counts the cells of a line, and adds the <see cref="Parts"/> of a long one.</summary>
    /// <param name="line">Line without the line break.</param>
    /// <param name="start">Index of the line in the text.</param>
    /// <param name="cancellationToken">Token that stops the work.</param>
    private long Measure(ReadOnlySpan<char> line, int start, CancellationToken cancellationToken)
    {
        var column = 0;
        var cell = 0L;
        var nextPart = PartLength;

        while (column < line.Length)
        {
            if (column >= nextPart)
            {
                cancellationToken.ThrowIfCancellationRequested();
                Parts.Add(new LinePart(start + column, cell));
                nextPart = column + PartLength;
            }

            var plainLength = CountPlainCharacters(line.Slice(column, Math.Min(line.Length - column, PartLength)));

            if (plainLength > 0)
            {
                column += plainLength;
                cell += plainLength;
                continue;
            }

            var reader = new LineReader(line, column, cell);
            reader.MoveNext();
            column = reader.EndColumn;
            cell = reader.EndCell;
        }

        return cell;
    }

    /// <summary>Counts the ASCII characters at the start of a text, which take one cell each.</summary>
    private static int CountPlainCharacters(ReadOnlySpan<char> text)
    {
        var length = text.IndexOfAnyExceptInRange(' ', '~');

        if (length < 0)
        {
            // The next part can begin with a mark of the last character
            return text.Length - 1;
        }

        var isMarkPossible = length > 0 && !char.IsAscii(text[length]);
        return isMarkPossible ? length - 1 : length;
    }

    /// <summary>Gets the index of the first character of a line in <see cref="Text"/>.</summary>
    internal int GetLineStart(int line) => LineStarts[line];

    /// <summary>Gets a line without the line break.</summary>
    internal ReadOnlySpan<char> GetLine(int line)
    {
        var start = LineStarts[line];

        if (line == LineCount - 1)
        {
            return Text[start..];
        }

        var withBreak = Text[start..LineStarts[line + 1]];
        return withBreak.EndsWith("\r\n") ? withBreak[..^2] : withBreak[..^1];
    }

    /// <summary>Reads the characters of a line from a column on. Can start up to one <see cref="LinePart"/> earlier.</summary>
    internal LineReader ReadFromColumn(int line, int column)
    {
        var start = LineStarts[line];
        return CreateReader(line, Parts.FindLast(start + column, static part => part.Start));
    }

    /// <summary>Reads the characters of a line from a cell on. Can start up to one <see cref="LinePart"/> earlier.</summary>
    internal LineReader ReadFromCell(int line, long cell)
    {
        var start = LineStarts[line];
        var text = GetLine(line);

        // Cells count from the start of each line, so only the parts of this line are in order
        ReadOnlySpan<LinePart> parts = CollectionsMarshal.AsSpan(Parts);
        var first = parts.FindLast(start, static part => part.Start) + 1;
        var end = parts.FindLast(start + text.Length, static part => part.Start) + 1;

        return CreateReader(line, first + parts[first..end].FindLast(cell, static part => part.Cell));
    }

    /// <summary>Reads the kinds of the characters of a line from a column on.</summary>
    internal TokenReader ReadTokens(int line, int column)
    {
        var start = LineStarts[line];
        return ReadTokensFrom(start + column, start);
    }

    /// <summary>Reads the brackets of a part of the text, without those in strings and comments. Only for a text with a <see cref="Language"/>.</summary>
    internal BracketReader ReadBrackets(int start, int end) => new(Language!, Text, ReadTokensFrom(start, lineStart: 0), start, end);

    /// <summary>Creates a reader that starts at or before an index in the text.</summary>
    private TokenReader ReadTokensFrom(int index, int lineStart)
    {
        if (States != null)
        {
            return new TokenReader(States.Read(index), lineStart);
        }

        ReadOnlySpan<TextToken> tokens = Tokens;
        var first = tokens.FindLast(index, static token => token.End) + 1;
        return new TokenReader(tokens[first..], index, Text.Length, lineStart);
    }

    /// <summary>Finds the line of a character.</summary>
    /// <param name="index">Index of the character in <see cref="Text"/>.</param>
    internal int FindLine(int index) => LineStarts.FindLast(index);

    /// <summary>Creates a reader at a part, or at the start of the line when the part is in another one.</summary>
    private LineReader CreateReader(int line, int part)
    {
        var start = LineStarts[line];
        var text = GetLine(line);

        if (part < 0 || Parts[part].Start < start)
        {
            return new LineReader(text, 0, 0);
        }

        return new LineReader(text, Parts[part].Start - start, Parts[part].Cell);
    }
}
