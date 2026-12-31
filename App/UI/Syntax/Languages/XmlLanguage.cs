using System.Buffers;

namespace ValveResourceFormat.UI.Syntax;

/// <summary>XML, such as the layouts and vector graphics of Panorama.</summary>
internal sealed class XmlLanguage() : SyntaxLanguage("<>/?=-.:", [BracketPair.Angle, BracketPair.Round],
    SyntaxRegion.BlockComment("<!--", "-->"),
    new SyntaxRegion(TokenKind.CharacterData, "<![CDATA[", "]]>") { NeedsCloser = true },
    new SyntaxRegion(TokenKind.String, "\"", "\"") { NeedsCloser = true },
    new SyntaxRegion(TokenKind.String, "'", "'") { NeedsCloser = true })
{
    // Indices in Regions
    private const int Comment = 0;
    private const int CharacterData = 1;
    private const int DoubleQuotes = 2;
    private const int SingleQuotes = 3;

    // Values of Lexer.Context
    private const byte BetweenTags = 0;
    private const byte BeforeTagName = 1;
    private const byte InsideTag = 2;
    private const byte BeforeValue = 3;

    /// <summary>Characters in a name beside letters, digits and the underscore.</summary>
    private const string NameMarks = "-.:";

    /// <summary>Length of the longest entity, which is <c>&amp;#x12345678;</c>.</summary>
    private const int LongestEntity = 12;

    private static readonly SearchValues<char> HexDigits = SearchValues.Create("0123456789abcdefABCDEF");
    private static readonly SearchValues<char> TextCharacters = SearchValues.Create("<>&");

    private static readonly SearchValues<char> AngleBrackets = BracketPair.CreateSearch([BracketPair.Angle]);
    private static readonly SearchValues<char> RoundBrackets = BracketPair.CreateSearch([BracketPair.Round]);

    internal override FoldFinder CreateFoldFinder(ReadOnlyMemory<char> text, List<int> lineStarts) => new ElementFoldFinder(text, lineStarts);

    /// <summary>Gets the brackets of a tag, or those of the code in the text or the value of an attribute.</summary>
    internal override SearchValues<char>? GetBrackets(TokenKind kind) => kind switch
    {
        TokenKind.TagBracket => AngleBrackets,
        TokenKind.Text or TokenKind.String => RoundBrackets,
        _ => null,
    };

    internal override void Read(ref Lexer lexer)
    {
        if (lexer.TryOpenRegion(Comment) || lexer.TryOpenRegion(CharacterData) || TryOpenTag(ref lexer))
        {
            return;
        }

        switch (lexer.Context)
        {
            case BetweenTags:
                ReadText(ref lexer);
                break;

            case BeforeTagName:
                ReadTagName(ref lexer);
                break;

            case BeforeValue:
                ReadValue(ref lexer);
                break;

            default:
                ReadTag(ref lexer);
                break;
        }
    }

    private static bool TryOpenTag(ref Lexer lexer)
    {
        var rest = lexer.Rest;

        if (rest[0] != '<' || rest.Length == 1)
        {
            return false;
        }

        var hasMark = rest[1] is '/' or '?';
        var hasName = rest[1] == '!' || Lexer.GetNameLength(rest[1..], NameMarks) > 0;

        if (!hasMark && !hasName)
        {
            return false;
        }

        var length = hasMark ? 2 : 1;
        lexer.Take(length, TokenKind.TagBracket);
        lexer.Context = BeforeTagName;
        return true;
    }

    /// <summary>Reads a bracket without a tag, an entity, or the text up to the next of them.</summary>
    private static void ReadText(ref Lexer lexer)
    {
        var rest = lexer.Rest;

        if (rest[0] is '<' or '>')
        {
            lexer.Take(1, TokenKind.TagBracket);
            return;
        }

        if (rest[0] == '&')
        {
            var entity = rest[..Math.Min(rest.Length, LongestEntity)];
            var end = entity.IndexOf(';');

            if (end > 0 && IsEntity(entity[1..end]))
            {
                lexer.Take(end + 1, TokenKind.Entity);
                return;
            }
        }

        var textLength = rest[1..].IndexOfAny(TextCharacters);
        var length = textLength < 0 ? rest.Length : textLength + 1;
        lexer.Take(length, TokenKind.Text);
    }

    private static bool IsEntity(ReadOnlySpan<char> name)
    {
        if (name.StartsWith("#x"))
        {
            return name.Length is > 2 and <= 10 && !name[2..].ContainsAnyExcept(HexDigits);
        }

        if (name.StartsWith('#'))
        {
            return name.Length is > 1 and <= 9 && !name[1..].ContainsAnyExceptInRange('0', '9');
        }

        return name is "amp" or "gt" or "lt" or "nbsp" or "quot" or "apos" or "copy" or "reg";
    }

    private void ReadTagName(ref Lexer lexer)
    {
        var rest = lexer.Rest;
        var mark = rest[0] == '!' ? 1 : 0;
        var length = mark + Lexer.GetNameLength(rest[mark..], NameMarks);
        lexer.Context = InsideTag;

        if (length == 0)
        {
            ReadTag(ref lexer);
            return;
        }

        lexer.Take(length, TokenKind.TagName);
    }

    /// <summary>Reads the end of a tag, the name of an attribute, or what is between them.</summary>
    private void ReadTag(ref Lexer lexer)
    {
        var rest = lexer.Rest;

        if (rest[0] == '>' || rest.StartsWith("/>") || rest.StartsWith("?>"))
        {
            var bracketLength = rest.IndexOf('>') + 1;
            lexer.Take(bracketLength, TokenKind.TagBracket);
            lexer.Context = BetweenTags;
            return;
        }

        if (rest[0] == '=')
        {
            lexer.Take(1, TokenKind.Text);
            lexer.Context = BeforeValue;
            return;
        }

        var length = Lexer.GetNameLength(rest, NameMarks);

        if (length == 0)
        {
            TakePlain(ref lexer);
            return;
        }

        var isAttribute = rest[length..].TrimStart().StartsWith('=');
        var kind = isAttribute ? TokenKind.AttributeName : TokenKind.Text;
        lexer.Take(length, kind);
    }

    private void ReadValue(ref Lexer lexer)
    {
        var rest = lexer.Rest;
        var spaces = rest.Length - rest.TrimStart().Length;

        if (spaces > 0)
        {
            lexer.Take(spaces, TokenKind.Text);
            return;
        }

        lexer.Context = InsideTag;

        if (lexer.TryOpenRegion(DoubleQuotes) || lexer.TryOpenRegion(SingleQuotes))
        {
            return;
        }

        var length = Lexer.GetNameLength(rest, NameMarks);

        if (length == 0)
        {
            ReadTag(ref lexer);
            return;
        }

        lexer.Take(length, TokenKind.String);
    }
}
