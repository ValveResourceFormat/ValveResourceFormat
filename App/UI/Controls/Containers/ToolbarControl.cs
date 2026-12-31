using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Small panels with buttons along the upper edge of a picture, which takes the pointer between them.</summary>
public static class ToolbarControl
{
    private sealed class Panel : Control
    {
        /// <summary>Corner radius in pixels at 100% scale, which runs parallel to the corners of the buttons.</summary>
        private const int Radius = Theme.FrameRadius + Theme.SmallSpacing;

        public static readonly LayoutStyle Style = new()
        {
            Width = new Sizing(Grows: false, FitsContent: true),
            Padding = new Edges(Theme.SmallSpacing),
            HidesWithoutContent = true,
        };

        public static readonly LayoutStyle ContentStyle = new()
        {
            Arrangement = Arrangement.Row,
            Gap = Theme.SmallSpacing,
            AlignY = Alignment.Center,
        };

        /// <summary>Whether the panel keeps clicks beside the buttons from the picture.</summary>
        public override bool IsInteractive => true;

        public override bool TakesFocus => false;

        public override bool TakesButton(MouseButton button) => false;

        /// <summary>Whether the panel keeps the wheel from the picture.</summary>
        public override bool TakesWheel => true;

        /// <summary>Whether the panel is above the picture, although Tab comes to the buttons first.</summary>
        public override bool IsRaised => true;

        public override void Draw(Painter painter) => painter.Box(Place, Theme.Current.AppMiddle, Radius);
    }

    /// <summary>
    /// Arranges a <see cref="ToolbarPanel"/> for each side along the upper edge of a <see cref="Ui.Stack"/>.
    /// Build the toolbar before the picture, so that Tab comes to the buttons first.
    /// </summary>
    public static Scope Toolbar(this Ui ui, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        => ui.OpenContainer(new LayoutStyle
        {
            Arrangement = Arrangement.Row,
            Width = Sizing.Grow,
            Padding = new Edges(Theme.Spacing),
            Gap = Theme.Spacing,
        }, file, line);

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
        ui.Enter(ui.Add<Panel>(Role.Group, "Toolbar", file, line, Panel.Style), file, line);
        var content = ui.OpenContainer(Panel.ContentStyle, file, line);
        ui.IsInToolbar = true;
        return content.WithOuter(2);
    }
}
