using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Heading above the texts and controls that belong to it, for a page of short texts.</summary>
public static class SectionControl
{
    /// <summary>Arranges content from top to bottom below a heading, over the free width.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="heading">Heading, which is also the group of the controls for automation.</param>
    public static Scope Section(this Ui ui, string heading, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var section = ui.OpenContainer(new LayoutStyle { Arrangement = Arrangement.Column, Width = Sizing.Grow, Gap = Theme.Spacing }, file, line);
        ui.GroupName = heading;
        ui.Label(heading, TextSize.Large, wraps: true, isBold: true, file: file, line: line);
        return section;
    }
}
