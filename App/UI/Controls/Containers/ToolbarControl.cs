using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Groups of buttons along the upper edge of a picture. Each group takes the pointer between its buttons.</summary>
public static class ToolbarControl
{
    /// <summary>Name of each panel, and group of the controls inside, for automation.</summary>
    private const string Name = "Toolbar";

    private sealed class Panel : Control
    {
        public static readonly LayoutStyle Style = new()
        {
            Width = new Sizing(Grows: false, FitsContent: true),
            HidesWithoutContent = true,
        };

        public static readonly LayoutStyle ContentStyle = new()
        {
            Arrangement = Arrangement.Row,
            Gap = Theme.SmallSpacing,
            AlignY = Alignment.Center,
        };

        /// <summary>Whether the panel keeps clicks between the buttons from the picture.</summary>
        public override bool IsInteractive => true;

        public override bool TakesFocus => false;

        public override bool TakesButton(MouseButton button) => false;

        /// <summary>Whether the panel keeps the wheel from the picture.</summary>
        public override bool TakesWheel => true;

        /// <summary>Whether the panel is above the picture, although Tab comes to the buttons first.</summary>
        public override bool IsRaised => true;
    }

    /// <summary>
    /// Arranges a <see cref="ToolbarPanel"/> for each side along the upper edge of a <see cref="Ui.Stack"/>.
    /// Build the toolbar before the picture, so that Tab comes to the buttons first.
    /// </summary>
    public static Scope Toolbar(this Ui ui, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        ui.ToolbarHeight = 0;

        return ui.OpenContainer(new LayoutStyle
        {
            Arrangement = Arrangement.Row,
            Width = Sizing.Grow,
            Padding = new Edges(Theme.Spacing),
            Gap = Theme.Spacing,
        }, file, line);
    }

    /// <summary>
    /// Arranges controls from left to right in a panel of a <see cref="Toolbar"/>. A panel without controls doesn't show.
    /// A click on a button leaves the focus where it is. A dropdown looks like a button, and gives the focus to the main control of the page.
    /// </summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="side">Place of the panel. Build all sides from left to right, also empty ones.</param>
    public static Scope ToolbarPanel(this Ui ui, ToolbarSide side, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        // The outer sides get the same width, which centers the middle one
        var sideStyle = new LayoutStyle
        {
            Arrangement = Arrangement.Row,
            Width = side == ToolbarSide.Middle ? default : Sizing.Grow,
            AlignX = side == ToolbarSide.Right ? Alignment.End : Alignment.Start,
        };

        ui.OpenContainer(sideStyle, file, line);
        var panel = ui.Add<Panel>(Role.Group, Name, file, line, Panel.Style);

        if (!panel.IsHidden)
        {
            ui.ToolbarHeight = Math.Max(ui.ToolbarHeight, ui.Scale.ToPixels(Theme.Spacing) + panel.Place.Height);
        }

        ui.Enter(panel, file, line);
        var content = ui.OpenContainer(Panel.ContentStyle, file, line);
        ui.IsInToolbar = true;
        ui.GroupName = Name;
        return content.WithOuter(2);
    }
}
