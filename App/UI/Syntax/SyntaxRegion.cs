using System.Buffers;

namespace ValveResourceFormat.UI.Syntax;

/// <summary>Token between an opener and a closer, in which nothing else counts, such as a string or comment.</summary>
internal sealed class SyntaxRegion
{
    /// <summary>First character of the closer, backslash and line breaks, as far as they count.</summary>
    private readonly SearchValues<char> Stops;

    public TokenKind Kind { get; }

    public string Opener { get; }

    /// <summary>Text at the end, or null for the end of the line.</summary>
    private readonly string? Closer;

    /// <summary>Whether the region can't go over a line break.</summary>
    private readonly bool IsOnOneLine;

    /// <summary>Whether a backslash belongs together with the next character.</summary>
    private readonly bool HasEscapes;

    /// <summary>Whether an opener without a closer is plain text. Otherwise the region goes on to the end of the text.</summary>
    public bool NeedsCloser { get; init; }

    public SyntaxRegion(TokenKind kind, string opener, string? closer, bool isOnOneLine = false, bool hasEscapes = false)
    {
        Kind = kind;
        Opener = opener;
        Closer = closer;
        IsOnOneLine = isOnOneLine;
        HasEscapes = hasEscapes;

        var stops = new List<char>();

        if (closer != null)
        {
            stops.Add(closer[0]);
        }

        if (isOnOneLine)
        {
            stops.Add('\r');
            stops.Add('\n');
        }

        if (hasEscapes)
        {
            stops.Add('\\');
        }

        Stops = SearchValues.Create([.. stops]);
    }

    /// <summary>Creates a comment that goes on to the end of the line.</summary>
    public static SyntaxRegion LineComment(string opener) => new(TokenKind.Comment, opener, closer: null, isOnOneLine: true);

    /// <summary>Creates a comment of any number of lines.</summary>
    public static SyntaxRegion BlockComment(string opener, string closer) => new(TokenKind.Comment, opener, closer);

    /// <summary>Creates a string within a line.</summary>
    public static SyntaxRegion Quoted(TokenKind kind, string quote) => new(kind, quote, quote, isOnOneLine: true, hasEscapes: true) { NeedsCloser = true };

    /// <summary>Searches for the end of the region.</summary>
    /// <param name="text">Whole text.</param>
    /// <param name="position">Index inside of the region, but not between a backslash and the next character.</param>
    /// <param name="limit">Exclusive end of the search.</param>
    /// <returns>The result, and the index behind the region, or the index from which the search can go on.</returns>
    public (RegionEnd End, int Position) FindEnd(ReadOnlySpan<char> text, int position, int limit)
    {
        limit = Math.Min(limit, text.Length);

        while (position < limit)
        {
            var distance = text[position..limit].IndexOfAny(Stops);

            if (distance < 0)
            {
                position = limit;
                break;
            }

            position += distance;

            if (IsOnOneLine && text[position] is '\r' or '\n')
            {
                return (Closer == null ? RegionEnd.Closed : RegionEnd.Missing, position);
            }

            if (HasEscapes && text[position] == '\\')
            {
                position = SkipEscape(text, position);
                continue;
            }

            if (text[position..].StartsWith(Closer))
            {
                return (RegionEnd.Closed, position + Closer!.Length);
            }

            position++;
        }

        if (position < text.Length)
        {
            return (RegionEnd.NotReached, position);
        }

        return (Closer == null ? RegionEnd.Closed : RegionEnd.Missing, position);
    }

    /// <summary>Gets the index behind a backslash and the escaped character. A line break can't be escaped.</summary>
    private int SkipEscape(ReadOnlySpan<char> text, int backslash)
    {
        var next = backslash + 1;
        var isEscaped = next < text.Length && !(IsOnOneLine && text[next] is '\r' or '\n');
        return isEscaped ? next + 1 : next;
    }
}
