using System.Buffers;

namespace ValveResourceFormat.UI.Syntax;

/// <summary>Two characters that enclose a part of a text.</summary>
internal readonly record struct BracketPair(char Opener, char Closer)
{
    public static BracketPair Round { get; } = new('(', ')');

    public static BracketPair Square { get; } = new('[', ']');

    public static BracketPair Curly { get; } = new('{', '}');

    public static BracketPair Angle { get; } = new('<', '>');

    /// <summary>Creates the search for the openers and closers of all given pairs.</summary>
    public static SearchValues<char> CreateSearch(BracketPair[] pairs)
    {
        var characters = new List<char>();

        foreach (var pair in pairs)
        {
            characters.Add(pair.Opener);
            characters.Add(pair.Closer);
        }

        return SearchValues.Create([.. characters]);
    }
}
