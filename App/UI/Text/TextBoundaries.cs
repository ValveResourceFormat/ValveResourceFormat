using System.Globalization;

namespace ValveResourceFormat.UI.Text;

/// <summary>Finds the characters and words between which the caret moves. A character includes all marks and emoji parts.</summary>
internal static class TextBoundaries
{
    /// <summary>Finds the end of the character at an index, or the end of the text.</summary>
    public static int GetNextCharacter(string text, int index) => index + StringInfo.GetNextTextElementLength(text, index);

    /// <summary>Finds the start of the last character before an index, or the start of the text.</summary>
    public static int GetPreviousCharacter(string text, int index)
    {
        var start = 0;

        while (start < text.Length)
        {
            var end = GetNextCharacter(text, start);

            if (end >= index)
            {
                break;
            }

            start = end;
        }

        return start;
    }

    /// <summary>Finds the start of the next word, or the end of the text. Spaces belong to the word before.</summary>
    public static int GetNextWord(string text, int index)
    {
        do
        {
            index = GetNextCharacter(text, index);
        }
        while (index < text.Length && !StartsWord(text, index));

        return index;
    }

    /// <summary>Finds the start of the last word before an index, or the start of the text.</summary>
    public static int GetPreviousWord(string text, int index)
    {
        var start = 0;
        var next = GetNextWord(text, start);

        while (next < index)
        {
            start = next;
            next = GetNextWord(text, start);
        }

        return start;
    }

    // The parts of a path are one word
    private static bool StartsWord(string text, int index) => text[index - 1] is not ('/' or '\\') && LineBreaks.IsAllowed(text, index);
}
