namespace ValveResourceFormat.UI.Syntax;

/// <summary>CSS of Panorama. Any name before a colon counts as a property, also in a selector.</summary>
internal sealed class CssLanguage() : SyntaxLanguage("\"/-", [BracketPair.Curly, BracketPair.Round],
    SyntaxRegion.Quoted(TokenKind.String, "\""),
    SyntaxRegion.BlockComment("/*", "*/"))
{
    internal override void Read(ref Lexer lexer)
    {
        if (lexer.TryOpenRegion())
        {
            return;
        }

        var rest = lexer.Rest;
        var length = Lexer.GetNameLength(rest, "-");

        if (length == 0)
        {
            TakePlain(ref lexer);
            return;
        }

        var colon = rest.Length - rest[length..].TrimStart().Length;

        if (colon < rest.Length && rest[colon] == ':' && !char.IsAsciiDigit(rest[0]))
        {
            lexer.Take(colon + 1, TokenKind.Keyword);
            return;
        }

        lexer.Take(length, TokenKind.Text);
    }
}
