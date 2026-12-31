using System.Globalization;
using System.Text;

namespace ValveResourceFormat.UI.Text;

/// <summary>Finds places where a line may break: after spaces, dashes and slashes, and between Chinese and Japanese characters.</summary>
internal static class LineBreaks
{
    private const char NoBreakSpace = '\u00A0';
    private const char NarrowNoBreakSpace = '\u202F';

    /// <summary>Whether a line may break before the character at an index, which is not the first one.</summary>
    public static bool IsAllowed(ReadOnlySpan<char> text, int index)
    {
        Rune.DecodeLastFromUtf16(text[..index], out var before, out _);
        Rune.DecodeFromUtf16(text[index..], out var after, out _);

        // Spaces stay at the end of the line
        if (Rune.IsWhiteSpace(after))
        {
            return false;
        }

        if (Rune.IsWhiteSpace(before))
        {
            return before.Value is not (NoBreakSpace or NarrowNoBreakSpace);
        }

        if (IsDashOrSlash(before.Value))
        {
            // Keep "-5", "--mcp" and "https://s2v.app" together
            var isBehindWord = index > 1 && !char.IsWhiteSpace(text[index - 2]) && !IsDashOrSlash(text[index - 2]);
            return isBehindWord && !IsDashOrSlash(after.Value);
        }

        return (IsEastAsian(before.Value) || IsEastAsian(after.Value)) && !OpensText(before) && !ClosesText(after);
    }

    private static bool IsDashOrSlash(int character) => character is '-' or '\u2013' or '\u2014' or '/' or '\\';

    /// <summary>Whether a character is Chinese or Japanese, punctuation and wide forms of Latin letters included.</summary>
    private static bool IsEastAsian(int character)
        => character is (>= 0x2E80 and <= 0x9FFF) or (>= 0xF900 and <= 0xFAFF) or (>= 0xFF00 and <= 0xFFEF) or (>= 0x20000 and <= 0x3FFFF);

    private static bool OpensText(Rune character)
        => Rune.GetUnicodeCategory(character) is UnicodeCategory.OpenPunctuation or UnicodeCategory.InitialQuotePunctuation;

    /// <summary>Whether a character never starts a line, such as a full stop or the mark of a long vowel.</summary>
    private static bool ClosesText(Rune character)
        => Rune.GetUnicodeCategory(character) is UnicodeCategory.ClosePunctuation or UnicodeCategory.FinalQuotePunctuation
            or UnicodeCategory.OtherPunctuation or UnicodeCategory.ModifierLetter;
}
