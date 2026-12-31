using ValveKeyValue;
using ValveResourceFormat.UI.Syntax;

namespace ValveResourceFormat.App.FileTypes;

/// <summary>Colors of KeyValues whose serializer or parser gives the place of each token.</summary>
internal static class KeyValuesTokens
{
    /// <summary>Converts a source map, whose spans are in the order of the text.</summary>
    public static TextToken[] Create(IReadOnlyList<KvSourceSpan> sourceMap)
    {
        var tokens = new TextToken[sourceMap.Count];

        for (var i = 0; i < tokens.Length; i++)
        {
            var span = sourceMap[i];
            tokens[i] = new TextToken(span.Start, span.End, GetKind(span.TokenType));
        }

        return tokens;
    }

    private static TokenKind GetKind(KVTokenType type) => type switch
    {
        KVTokenType.Key => TokenKind.DataKey,
        KVTokenType.String => TokenKind.DataString,
        KVTokenType.Identifier => TokenKind.DataIdentifier,
        KVTokenType.Flag => TokenKind.DataFlag,
        KVTokenType.BinaryBlob => TokenKind.DataBinary,
        KVTokenType.Condition => TokenKind.DataCondition,
        KVTokenType.ObjectStart or KVTokenType.ObjectEnd or KVTokenType.ArrayStart or KVTokenType.ArrayEnd or KVTokenType.Assignment => TokenKind.DataBrace,
        KVTokenType.Comment or KVTokenType.CommentBlock or KVTokenType.Header => TokenKind.DataComment,
        KVTokenType.IncludeAndAppend or KVTokenType.IncludeAndMerge => TokenKind.DataInclude,
        _ => TokenKind.Text,
    };
}
