using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Rows of properties that belong together, below a title without a frame.</summary>
public static class PropertySectionControl
{
    private static readonly LayoutStyle TitleStyle = new()
    {
        Arrangement = Arrangement.Row,
        Width = Sizing.Grow,

        // Apart from the rows of the section before
        Padding = new Edges(0, Theme.Spacing, 0, 0),
    };

    /// <summary>
    /// Arranges a <see cref="PropertyRowControl.PropertyRow"/> for each property from top to bottom below a title.
    /// Goes into <see cref="PropertyRowControl.PropertyRows"/> together with the other sections, and can't be folded.
    /// </summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="title">Title in capitals, which is also the group of the controls for automation. Null for rows without a title.</param>
    /// <param name="isTitleAtEnd">Whether the title ends where the names of the rows end, or else starts at the left.</param>
    public static Scope PropertySection(this Ui ui, string? title, bool isTitleAtEnd = false, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var section = ui.OpenContainer(new LayoutStyle { Arrangement = Arrangement.Column, Width = Sizing.Grow, Gap = Theme.SmallSpacing }, file, line);

        if (title != null)
        {
            ui.GroupName = title;
            AddTitle(ui, title, isTitleAtEnd, file, line);
        }

        return section;
    }

    private static void AddTitle(Ui ui, string title, bool isAtEnd, string file, int line)
    {
        var nameStyle = new LayoutStyle
        {
            // At the end, the same place as the name of a row
            Width = isAtEnd ? new Sizing(Grows: true, Share: 0.5) : Sizing.Grow,
            Padding = new Edges(0, 0, Theme.SmallSpacing, 0),
            AlignX = isAtEnd ? Alignment.End : Alignment.Start,
        };

        using (ui.OpenContainer(TitleStyle, file, line))
        using (ui.OpenContainer(nameStyle, file, line))
        {
            ui.Label(title, TextSize.Small, file: file, line: line);
        }
    }
}
