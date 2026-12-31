using System.Globalization;
using System.Text;

namespace ValveResourceFormat.UI.Text;

/// <summary>
/// Number of cells that a character takes in the grid of a <see cref="TextDocument"/>.
/// Depends only on the character and not on a font, so that any thread can measure a text.
/// </summary>
internal static class CharacterCells
{
    /// <summary>Distance in cells between two tab stops. No character takes more cells than a tab.</summary>
    public const int TabWidth = 4;

    /// <summary>Character that asks for the emoji form of the character before.</summary>
    public const char EmojiSelector = '\uFE0F';

    /// <summary>
    /// First and last code points of the characters that are as wide as high, in ascending order.
    /// These are the wide and fullwidth characters of Unicode, with all symbols of the emoji blocks.
    /// </summary>
    private static readonly (int First, int Last)[] WideRanges =
    [
        (0x1100, 0x115F),
        (0x231A, 0x231B),
        (0x2329, 0x232A),
        (0x23E9, 0x23EC),
        (0x23F0, 0x23F0),
        (0x23F3, 0x23F3),
        (0x25FD, 0x25FE),
        (0x2614, 0x2615),
        (0x2630, 0x2637),
        (0x2648, 0x2653),
        (0x267F, 0x267F),
        (0x268A, 0x268F),
        (0x2693, 0x2693),
        (0x26A1, 0x26A1),
        (0x26AA, 0x26AB),
        (0x26BD, 0x26BE),
        (0x26C4, 0x26C5),
        (0x26CE, 0x26CE),
        (0x26D4, 0x26D4),
        (0x26EA, 0x26EA),
        (0x26F2, 0x26F3),
        (0x26F5, 0x26F5),
        (0x26FA, 0x26FA),
        (0x26FD, 0x26FD),
        (0x2705, 0x2705),
        (0x270A, 0x270B),
        (0x2728, 0x2728),
        (0x274C, 0x274C),
        (0x274E, 0x274E),
        (0x2753, 0x2755),
        (0x2757, 0x2757),
        (0x2795, 0x2797),
        (0x27B0, 0x27B0),
        (0x27BF, 0x27BF),
        (0x2B1B, 0x2B1C),
        (0x2B50, 0x2B50),
        (0x2B55, 0x2B55),
        (0x2E80, 0x303E),
        (0x3041, 0xA4C6),
        (0xA960, 0xA97C),
        (0xAC00, 0xD7A3),
        (0xF900, 0xFAFF),
        (0xFE10, 0xFE19),
        (0xFE30, 0xFE6B),
        (0xFF01, 0xFF60),
        (0xFFE0, 0xFFE6),
        (0x16FE0, 0x1B2FB),
        (0x1D300, 0x1D376),
        (0x1F004, 0x1F004),
        (0x1F0CF, 0x1F0CF),
        (0x1F18E, 0x1F18E),
        (0x1F191, 0x1F19A),
        (0x1F200, 0x1F202),
        (0x1F210, 0x1F23B),
        (0x1F240, 0x1F248),
        (0x1F250, 0x1F251),
        (0x1F260, 0x1F265),
        (0x1F300, 0x1FAFF),
        (0x20000, 0x3FFFD),
    ];

    /// <summary>Gets the number of cells of a character.</summary>
    /// <param name="character">Character with all marks and emoji parts.</param>
    /// <param name="cell">Index of the first cell in the line, which decides the width of a tab.</param>
    public static int GetCount(ReadOnlySpan<char> character, long cell)
    {
        if (character[0] == '\t')
        {
            return TabWidth - (int)(cell % TabWidth);
        }

        if (character.Length == 1 && character[0] < WideRanges[0].First)
        {
            return 1;
        }

        if (character.Contains(EmojiSelector))
        {
            return 2;
        }

        var count = 0;

        foreach (var part in character.EnumerateRunes())
        {
            if (IsWide(part))
            {
                return 2;
            }

            if (!IsMark(part))
            {
                count++;
            }
        }

        // A mark without a letter before takes a cell too
        return Math.Max(count, 1);
    }

    private static bool IsWide(Rune character)
    {
        foreach (var (first, last) in WideRanges)
        {
            if (character.Value <= last)
            {
                return character.Value >= first;
            }
        }

        return false;
    }

    /// <summary>Whether a character takes no cell, such as an accent of the letter before.</summary>
    public static bool IsMark(Rune character) => Rune.GetUnicodeCategory(character)
        is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark or UnicodeCategory.Format;
}
