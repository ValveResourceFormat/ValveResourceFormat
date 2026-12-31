namespace ValveResourceFormat.UI.Syntax;

/// <summary>JavaScript and TypeScript. A regex literal is read like any other code.</summary>
internal sealed class ScriptLanguage() : SyntaxLanguage("\"'`/.", [BracketPair.Round, BracketPair.Curly],
    SyntaxRegion.Quoted(TokenKind.CodeString, "\""),
    SyntaxRegion.Quoted(TokenKind.CodeString, "'"),
    new SyntaxRegion(TokenKind.Text, "`", "`", hasEscapes: true) { NeedsCloser = true },
    SyntaxRegion.LineComment("//"),
    SyntaxRegion.BlockComment("/*", "*/"))
{
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> Keywords = CreateWords(
        "true false break case catch const continue default delete do else export for function if in instanceof new null return "
        + "switch this throw try var void while with typeof");

    internal override bool MatchesAround => false;

    internal override FoldFinder CreateFoldFinder(ReadOnlyMemory<char> text, List<int> lineStarts)
        => new BracketFoldFinder(text, lineStarts, this, [BracketPair.Curly], foldsComments: true);

    private protected override TokenKind GetWordKind(ReadOnlySpan<char> word) => Keywords.Contains(word) ? TokenKind.Keyword : TokenKind.Text;
}
