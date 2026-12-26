using System.Globalization;

namespace ValveResourceFormat.UI.Text;

/// <summary>Finds places where a line may break: after spaces, dashes and slashes, and between Chinese and Japanese characters.</summary>
internal static class LineBreaks
{
    private const char NoBreakSpace = '\u00A0';
    private const char NarrowNoBreakSpace = '\u202F';

    /// <summary>Whether a line may break before the character at an index, which is not the first one.</summary>
    public static bool IsAllowed(ReadOnlySpan<char> text, int index)
    {
        var before = text[index - 1];
        var after = text[index];

        // Spaces stay at the end of the line
        if (char.IsWhiteSpace(after))
        {
            return false;
        }

        if (char.IsWhiteSpace(before))
        {
            return before is not (NoBreakSpace or NarrowNoBreakSpace);
        }

        if (IsDashOrSlash(before))
        {
            // Keep "-5", "--mcp" and "https://s2v.app" together
            var isBehindWord = index > 1 && !char.IsWhiteSpace(text[index - 2]) && !IsDashOrSlash(text[index - 2]);
            return isBehindWord && !IsDashOrSlash(after);
        }

        return (IsEastAsian(before) || IsEastAsian(after)) && !OpensText(before) && !ClosesText(after);
    }

    private static bool IsDashOrSlash(char character) => character is '-' or '\u2013' or '\u2014' or '/' or '\\';

    /// <summary>Whether a character is Chinese or Japanese, punctuation and wide forms of Latin letters included.</summary>
    private static bool IsEastAsian(char character) => character is (>= '\u2E80' and <= '\u9FFF') or (>= '\uF900' and <= '\uFAFF') or (>= '\uFF00' and <= '\uFFEF');

    private static bool OpensText(char character)
        => char.GetUnicodeCategory(character) is UnicodeCategory.OpenPunctuation or UnicodeCategory.InitialQuotePunctuation;

    /// <summary>Whether a character never starts a line, such as a full stop or the mark of a long vowel.</summary>
    private static bool ClosesText(char character)
        => char.GetUnicodeCategory(character) is UnicodeCategory.ClosePunctuation or UnicodeCategory.FinalQuotePunctuation
            or UnicodeCategory.OtherPunctuation or UnicodeCategory.ModifierLetter;
}
