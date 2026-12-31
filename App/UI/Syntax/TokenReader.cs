namespace ValveResourceFormat.UI.Syntax;

/// <summary>Goes over the tokens of a text, or gives the kind of each character from left to right.</summary>
internal ref struct TokenReader
{
    /// <summary>Lexer for a text without <see cref="Tokens"/>.</summary>
    private Lexer Lexer;

    /// <summary>Tokens that end behind the current one, or none when the <see cref="Lexer"/> finds them.</summary>
    private ReadOnlySpan<TextToken> Tokens;

    /// <summary>Whether the <see cref="Lexer"/> finds the tokens.</summary>
    private readonly bool HasLexer;

    /// <summary>Index in the text of the first character of the line.</summary>
    private readonly int LineStart;

    /// <summary>Index behind the last character to read. Only for a text with <see cref="Tokens"/>.</summary>
    private readonly int TextEnd;

    /// <summary>Index of the current token in the text.</summary>
    public int Start { get; private set; }

    /// <summary>Index behind the current token.</summary>
    public int End { get; private set; }

    /// <summary>Kind of the current token.</summary>
    public TokenKind Kind { get; private set; }

    /// <param name="lexer">Lexer that starts at or before the first character to read.</param>
    /// <param name="lineStart">Index in the text of the first character of the line.</param>
    public TokenReader(Lexer lexer, int lineStart)
    {
        Lexer = lexer;
        HasLexer = true;
        LineStart = lineStart;
        End = lexer.Position;
    }

    /// <param name="tokens">Tokens in the order of the text, from the first one that ends behind the first character to read.</param>
    /// <param name="start">Index in the text of the first character to read.</param>
    /// <param name="textEnd">Length of the text.</param>
    /// <param name="lineStart">Index in the text of the first character of the line.</param>
    public TokenReader(ReadOnlySpan<TextToken> tokens, int start, int textEnd, int lineStart)
    {
        Tokens = tokens;
        TextEnd = textEnd;
        LineStart = lineStart;
        End = start;
    }

    /// <summary>Goes to the next token. The text between two <see cref="Tokens"/> is a token too.</summary>
    /// <returns>False at the end of the text.</returns>
    public bool MoveNext()
    {
        Start = End;

        if (HasLexer)
        {
            var hasNext = Lexer.MoveNext();
            End = Lexer.Position;
            Kind = Lexer.Kind;
            return hasNext;
        }

        if (!Tokens.IsEmpty && Tokens[0].Start <= Start)
        {
            End = Tokens[0].End;
            Kind = Tokens[0].Kind;
            Tokens = Tokens[1..];
            return true;
        }

        End = Tokens.IsEmpty ? TextEnd : Tokens[0].Start;
        Kind = TokenKind.Text;
        return End > Start;
    }

    /// <summary>Gets the kind of a character, which must not be left of the one in the last call.</summary>
    /// <param name="column">Index of the character in the line.</param>
    public TokenKind GetKind(int column)
    {
        var index = LineStart + column;

        while (End <= index && MoveNext())
        {
            // Tokens before the character don't show
        }

        return End > index ? Kind : TokenKind.Text;
    }
}
