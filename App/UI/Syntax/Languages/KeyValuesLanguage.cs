namespace ValveResourceFormat.UI.Syntax;

/// <summary>KeyValues, in which every token ends with the line. An unquoted path such as <c>custom/*</c> starts no comment.</summary>
internal sealed class KeyValuesLanguage() : SyntaxLanguage("\"/<.", [BracketPair.Square, BracketPair.Curly],
    SyntaxRegion.Quoted(TokenKind.String, "\""),
    SyntaxRegion.LineComment("//"))
{
    internal override FoldFinder CreateFoldFinder(ReadOnlyMemory<char> text, List<int> lineStarts)
        => new BracketFoldFinder(text, lineStarts, this, Brackets);

    internal override void Read(ref Lexer lexer)
    {
        if (!TryTakeHeader(ref lexer))
        {
            base.Read(ref lexer);
        }
    }

    /// <summary>Takes a line that is only an XML comment, such as the header of KeyValues 3.</summary>
    private static bool TryTakeHeader(ref Lexer lexer)
    {
        const string Opener = "<!--";
        var rest = lexer.Rest;

        if (!rest.StartsWith(Opener) || !lexer.IsLineStart())
        {
            return false;
        }

        var lineEnd = rest.IndexOfAny('\r', '\n');
        var length = lineEnd < 0 ? rest.Length : lineEnd;

        if (!rest[Opener.Length..length].TrimEnd().EndsWith("-->"))
        {
            return false;
        }

        lexer.Take(length, TokenKind.Comment);
        return true;
    }

    private protected override TokenKind GetWordKind(ReadOnlySpan<char> word) => word is "true" or "false" or "null" ? TokenKind.Number : TokenKind.Text;
}
