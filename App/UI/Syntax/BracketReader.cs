using System.Buffers;

namespace ValveResourceFormat.UI.Syntax;

/// <summary>Goes over the brackets of a text, without those in strings and comments.</summary>
/// <param name="language">Language that knows which tokens have brackets.</param>
/// <param name="text">Whole text.</param>
/// <param name="tokens">Tokens that start at or before the first character to read.</param>
/// <param name="start">Index of the first character to read.</param>
/// <param name="end">Index behind the last character to read.</param>
internal ref struct BracketReader(SyntaxLanguage language, ReadOnlySpan<char> text, TokenReader tokens, int start, int end)
{
    private readonly ReadOnlySpan<char> Text = text;

    private TokenReader Tokens = tokens;

    /// <summary>Brackets that count in the current token, or null for none.</summary>
    private SearchValues<char>? Characters;

    /// <summary>Index from which the search goes on.</summary>
    private int Next = start;

    /// <summary>Index of the current bracket in the text.</summary>
    public int Position { get; private set; }

    public readonly char Character => Text[Position];

    /// <summary>Goes to the next bracket.</summary>
    /// <returns>False without another one.</returns>
    public bool MoveNext()
    {
        while (Next < end)
        {
            if (Next >= Tokens.End)
            {
                if (!Tokens.MoveNext())
                {
                    return false;
                }

                Characters = language.GetBrackets(Tokens.Kind);
                continue;
            }

            var tokenEnd = Math.Min(Tokens.End, end);
            var distance = Characters == null ? -1 : Text[Next..tokenEnd].IndexOfAny(Characters);

            if (distance >= 0)
            {
                Position = Next + distance;
                Next = Position + 1;
                return true;
            }

            Next = tokenEnd;
        }

        return false;
    }
}
