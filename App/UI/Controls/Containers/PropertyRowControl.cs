using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Rows of a sidebar with the name and the controls of a property, such as a parameter of a material.</summary>
public static class PropertyRowControl
{
    private static readonly LayoutStyle ControlsStyle = new()
    {
        Arrangement = Arrangement.Row,
        Width = Sizing.Grow,
        Gap = Theme.SmallSpacing,
        AlignX = Alignment.End,
        AlignY = Alignment.Center,
        ShrinksLastChildLast = true,
    };

    /// <summary>
    /// Arranges a <see cref="PropertyRow"/> or <see cref="WidePropertyRow"/> for each property from top to bottom.
    /// The space between them is the same as between the controls in a row.
    /// </summary>
    public static Scope PropertyRows(this Ui ui, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        => ui.OpenContainer(new LayoutStyle { Arrangement = Arrangement.Column, Gap = Theme.SmallSpacing }, file, line);

    /// <summary>
    /// Arranges controls from left to right in the right half of a row, beside a name.
    /// The rows in <see cref="PropertyRows"/> line up and are equally high.
    /// Controls that don't grow are at the right end, and shrink only after the fields and the name.
    /// </summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name of the property, on one line.</param>
    /// <param name="isNameAtEnd">Whether the name is at the right end of its half, beside the controls.</param>
    public static Scope PropertyRow(this Ui ui, string name, bool isNameAtEnd = false, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        ui.OpenContainer(new LayoutStyle { Arrangement = Arrangement.Row, Width = Sizing.Grow, AlignY = Alignment.Center }, file, line);
        ui.RowName = name;

        var nameStyle = new LayoutStyle
        {
            Width = new Sizing(Grows: true, Share: 0.5),

            // As high as a field, also beside a control that is lower
            Padding = Theme.FramePadding with { Left = 0, Right = Theme.SmallSpacing },
            AlignX = isNameAtEnd ? Alignment.End : Alignment.Start,

            // The padding would stay without the name
            HideOrder = 1,
        };

        using (ui.OpenContainer(nameStyle, file, line))
        {
            ui.Label(name, file: file, line: line);
        }

        return ui.OpenContainer(ControlsStyle, file, line).WithOuter(1);
    }

    /// <summary>
    /// Arranges controls from left to right over the whole width, between rows of <see cref="PropertyRow"/>.
    /// For a check box that shows the name, and for a vector below the row with the name.
    /// </summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name of the property for automation.</param>
    public static Scope WidePropertyRow(this Ui ui, string name, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var controls = ui.OpenContainer(ControlsStyle, file, line);
        ui.RowName = name;
        return controls;
    }
}
