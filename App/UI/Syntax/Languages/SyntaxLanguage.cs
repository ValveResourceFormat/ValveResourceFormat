using System.Buffers;

namespace ValveResourceFormat.UI.Syntax;

/// <summary>Language of a text, which finds the kind of each token.</summary>
public abstract class SyntaxLanguage
{
    /// <summary>Largest number of <see cref="Regions"/>.</summary>
    internal const int MostRegions = 5;

    /// <summary>KeyValues of any version, and the default for a text of an unknown language.</summary>
    public static SyntaxLanguage KeyValues { get; } = new KeyValuesLanguage();

    public static SyntaxLanguage Xml { get; } = new XmlLanguage();

    /// <summary>JavaScript and TypeScript.</summary>
    public static SyntaxLanguage Script { get; } = new ScriptLanguage();

    public static SyntaxLanguage Css { get; } = new CssLanguage();

    /// <summary>GLSL and HLSL, with the names in the source files of Source 2 shaders.</summary>
    public static SyntaxLanguage Shader { get; } = new ShaderLanguage();

    /// <summary>Strings and comments. The first one whose opener matches counts.</summary>
    internal SyntaxRegion[] Regions { get; }

    /// <summary>Two kinds of brackets that a text viewer marks at the caret.</summary>
    internal BracketPair[] Brackets { get; }

    /// <summary>Whether the brackets around the caret are marked, or only a pair with a bracket beside the caret.</summary>
    internal virtual bool MatchesAround => true;

    /// <summary>Openers and closers of <see cref="Brackets"/>.</summary>
    private readonly SearchValues<char> BracketCharacters;

    /// <summary>ASCII characters with which no token begins.</summary>
    private readonly SearchValues<char> PlainCharacters;

    /// <param name="special">Characters with which a token can begin, except for letters, digits and the underscore.</param>
    /// <param name="brackets">Two kinds of brackets that a text viewer marks at the caret.</param>
    /// <param name="regions">Strings and comments, at most <see cref="MostRegions"/>.</param>
    internal SyntaxLanguage(string special, BracketPair[] brackets, params SyntaxRegion[] regions)
    {
        Regions = regions;
        Brackets = brackets;
        BracketCharacters = BracketPair.CreateSearch(brackets);

        var plain = new List<char>();

        for (var character = '\0'; char.IsAscii(character); character++)
        {
            if (!Lexer.IsWordPart(character) && !special.Contains(character, StringComparison.Ordinal))
            {
                plain.Add(character);
            }
        }

        PlainCharacters = SearchValues.Create([.. plain]);
    }

    /// <summary>Creates the search for the blocks of a text that can fold. By default, these are between braces.</summary>
    /// <param name="text">Whole text.</param>
    /// <param name="lineStarts">Index in the text of the first character of each line.</param>
    internal virtual FoldFinder CreateFoldFinder(ReadOnlyMemory<char> text, List<int> lineStarts)
        => new BracketFoldFinder(text, lineStarts, this, [BracketPair.Curly]);

    /// <summary>Gets the brackets that count in a token, or null for a string, comment or other token without brackets.</summary>
    internal virtual SearchValues<char>? GetBrackets(TokenKind kind)
        => kind is TokenKind.Text or TokenKind.DataBrace or TokenKind.DataBinary ? BracketCharacters : null;

    /// <summary>Takes the next token of a lexer, which is outside of regions and words.</summary>
    internal virtual void Read(ref Lexer lexer)
    {
        if (lexer.TryOpenRegion() || lexer.TryTakeNumber())
        {
            return;
        }

        var length = Lexer.GetNameLength(lexer.Rest);

        if (length == 0)
        {
            TakePlain(ref lexer);
            return;
        }

        var kind = GetWordKind(lexer.Rest[..length]);
        lexer.Take(length, kind);
    }

    /// <summary>Gets the kind of a word that is no number.</summary>
    private protected virtual TokenKind GetWordKind(ReadOnlySpan<char> word) => TokenKind.Text;

    /// <summary>Takes a character without a meaning and all plain ones behind.</summary>
    private protected void TakePlain(ref Lexer lexer)
    {
        var rest = lexer.Rest;
        var plainLength = rest[1..].IndexOfAnyExcept(PlainCharacters);
        var length = plainLength < 0 ? rest.Length : plainLength + 1;
        lexer.Take(length, TokenKind.Text);
    }

    /// <summary>Creates a set of words that is searched without creating strings.</summary>
    /// <param name="words">Words, separated by spaces.</param>
    internal static HashSet<string>.AlternateLookup<ReadOnlySpan<char>> CreateWords(string words)
    {
        var set = new HashSet<string>(words.Split(' '));
        return set.GetAlternateLookup<ReadOnlySpan<char>>();
    }
}
