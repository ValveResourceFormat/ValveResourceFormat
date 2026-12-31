using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Text in place of content that is empty.</summary>
public static class PlaceholderControl
{
    /// <summary>Fills the free space, with a text in the middle.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="text">Text on one line, such as "Nothing to show".</param>
    public static void Placeholder(this Ui ui, string text, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var style = new LayoutStyle
        {
            Width = Sizing.Grow,
            Height = Sizing.Grow,
            AlignX = Alignment.Center,
            AlignY = Alignment.Center,
        };

        using (ui.OpenContainer(style, file, line))
        {
            ui.Label(text, isSoft: true, file: file, line: line);
        }
    }
}
