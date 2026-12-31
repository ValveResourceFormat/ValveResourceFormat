using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace ValveResourceFormat.UI.Syntax;

/// <summary>
/// Reads the tokens of a text one after another. A token depends only on the text and the <see cref="LexerCheckpoint"/> before,
/// so a lexer can start at any of them.
/// </summary>
internal ref partial struct Lexer
{
    /// <summary>Longest token in characters. A longer one is split.</summary>
    public const int LongestPiece = 1024;

    /// <summary>Index in the text for each entry of <see cref="SyntaxLanguage.Regions"/>.</summary>
    [InlineArray(SyntaxLanguage.MostRegions)]
    private struct RegionIndices
    {
        private int First;
    }

    private readonly SyntaxLanguage Language;

    /// <summary>Text up to the end of the last token to find.</summary>
    private readonly ReadOnlySpan<char> Text;

    /// <summary>All checkpoints that are known.</summary>
    private readonly ReadOnlySpan<LexerCheckpoint> Checkpoints;

    /// <summary>Indices up to which no closer was found, so that no opener before searches again.</summary>
    private RegionIndices UnclosedUntil;

    /// <inheritdoc cref="LexerCheckpoint.Region"/>
    private byte Region;

    /// <inheritdoc cref="LexerCheckpoint.Context"/>
    public byte Context { get; set; }

    /// <summary>Index behind the current token.</summary>
    public int Position { get; private set; }

    /// <summary>Kind of the current token.</summary>
    public TokenKind Kind { get; private set; }

    public readonly LexerCheckpoint Checkpoint => new(Position, Region, Context);

    /// <summary>Text behind the current token, up to the longest token. Never empty while the language reads a token.</summary>
    public readonly ReadOnlySpan<char> Rest => Text.Slice(Position, Math.Min(Text.Length - Position, LongestPiece));

    /// <param name="language">Language of the text.</param>
    /// <param name="text">Text up to the end of the last token to find.</param>
    /// <param name="start">Place of the first token.</param>
    /// <param name="checkpoints">All checkpoints that are known, or none to find them.</param>
    public Lexer(SyntaxLanguage language, ReadOnlySpan<char> text, LexerCheckpoint start, ReadOnlySpan<LexerCheckpoint> checkpoints)
    {
        Language = language;
        Text = text;
        Checkpoints = checkpoints;
        Position = start.Position;
        Region = start.Region;
        Context = start.Context;
    }

    /// <summary>Goes to the next token. Text without a meaning is a token too.</summary>
    /// <returns>False at the end of the text.</returns>
    public bool MoveNext()
    {
        if (Position == Text.Length)
        {
            return false;
        }

        if (Region > 0)
        {
            ReadRegion();
        }
        else if (IsInsideWord())
        {
            Take(GetNameLength(Rest), TokenKind.Text);
        }
        else
        {
            Language.Read(ref this);
        }

        return true;
    }

    /// <summary>Makes the next characters the current token.</summary>
    public void Take(int length, TokenKind kind)
    {
        Position += length;
        Kind = kind;
    }

    /// <summary>Whether the last piece has split a long word.</summary>
    private readonly bool IsInsideWord() => IsWordPart(Text[Position]) && Position > 0 && IsWordPart(Text[Position - 1]);

    /// <summary>Whether the next character is the first one of a line.</summary>
    public readonly bool IsLineStart() => Position == 0 || Text[Position - 1] is '\r' or '\n';

    /// <summary>Whether a character is a letter, digit, mark or underscore, as in <c>\w</c> of a regex.</summary>
    public static bool IsWordPart(char character)
    {
        if (char.IsAscii(character))
        {
            return char.IsAsciiLetterOrDigit(character) || character == '_';
        }

        return char.IsLetterOrDigit(character) || char.GetUnicodeCategory(character)
            is UnicodeCategory.NonSpacingMark or UnicodeCategory.ConnectorPunctuation;
    }

    /// <summary>Gets the length of the word or name at the start of a text, or 0.</summary>
    /// <param name="text">Text to read.</param>
    /// <param name="marks">Characters that a name has beside those of a word.</param>
    public static int GetNameLength(ReadOnlySpan<char> text, string marks = "")
    {
        var length = 0;

        while (length < text.Length && (IsWordPart(text[length]) || marks.Contains(text[length], StringComparison.Ordinal)))
        {
            length++;
        }

        return length;
    }

    [GeneratedRegex("""
        ^(?>
            # Hexadecimal
            0x[0-9A-Fa-f]+
            |
            # Decimal, where a point needs a digit or name behind
            (?: [0-9]+ (?: \.(?=\w) [0-9]* )? | \.[0-9]+ )
            (?: [eE][+-]?[0-9]+ )?
        )
        [fu]? (?!\w)
        |
        # Only the point belongs to the number, as in "1.xyz"
        ^[0-9]+ \.(?=[^\W0-9])
        """, RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex Number { get; }

    /// <summary>Takes a number, if one starts behind the current token.</summary>
    public bool TryTakeNumber()
    {
        var rest = Rest;

        if (rest[0] != '.' && !char.IsAsciiDigit(rest[0]))
        {
            return false;
        }

        var before = Position == 0 ? '\0' : Text[Position - 1];

        // A point after a word or another point belongs to no number
        if (rest[0] == '.' && (before == '.' || IsWordPart(before)))
        {
            return false;
        }

        foreach (var match in Number.EnumerateMatches(rest))
        {
            // The rest of a longer one would be missing
            if (match.Length < LongestPiece)
            {
                Take(match.Length, TokenKind.Number);
                return true;
            }
        }

        return false;
    }

    /// <summary>Takes the first piece of any region of the language, if one starts behind the current token.</summary>
    public bool TryOpenRegion()
    {
        for (var i = 0; i < Language.Regions.Length; i++)
        {
            if (TryOpenRegion(i))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Takes the first piece of a region, if one starts behind the current token.</summary>
    /// <param name="index">Index of the region in <see cref="SyntaxLanguage.Regions"/>.</param>
    public bool TryOpenRegion(int index)
    {
        var region = Language.Regions[index];

        if (Position < UnclosedUntil[index] || !Text[Position..].StartsWith(region.Opener))
        {
            return false;
        }

        var (end, position) = region.FindEnd(Text, Position + region.Opener.Length, Position + LongestPiece);

        if (region.NeedsCloser && end != RegionEnd.Closed && !IsClosedLater(index, position))
        {
            return false;
        }

        if (end == RegionEnd.NotReached)
        {
            Region = (byte)(index + 1);
        }

        Take(position - Position, region.Kind);
        return true;
    }

    /// <summary>
    /// Finds out whether a region that starts behind the current token has a closer.
    /// The search ends at the next checkpoint, whose region tells whether this one is still open.
    /// </summary>
    /// <param name="index">Index of the region in <see cref="SyntaxLanguage.Regions"/>.</param>
    /// <param name="position">Index up to which no closer was found.</param>
    private bool IsClosedLater(int index, int position)
    {
        var next = Position / LexerStates.Distance + 1;
        var hasNext = next < Checkpoints.Length;
        var limit = hasNext ? Checkpoints[next].Position : Text.Length;
        var (end, searchEnd) = Language.Regions[index].FindEnd(Text, position, limit);

        // Not RegionEnd.NotReached, because a text that is known only up to the checkpoint gives RegionEnd.Missing
        var isOpenThere = hasNext && searchEnd >= limit && Checkpoints[next].Region == index + 1;

        if (end == RegionEnd.Closed || isOpenThere)
        {
            return true;
        }

        UnclosedUntil[index] = searchEnd;
        return false;
    }

    /// <summary>Takes the next piece of the current region.</summary>
    private void ReadRegion()
    {
        var region = Language.Regions[Region - 1];
        var (end, position) = region.FindEnd(Text, Position, Position + LongestPiece);

        if (end != RegionEnd.NotReached)
        {
            Region = 0;
        }

        Take(position - Position, region.Kind);
    }
}
