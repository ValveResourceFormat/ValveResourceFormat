using System.Drawing;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Heading of a panel that the user can close.</summary>
public static class PanelHeadingControl
{
    private sealed class Heading : Control
    {
        public static readonly LayoutStyle Style = new()
        {
            Arrangement = Arrangement.Row,
            Width = Sizing.Grow,
            Padding = new Edges(Theme.Spacing),
            Gap = Theme.Spacing,
            AlignY = Alignment.Center,
        };

        public ItemCloseButton? CloseButton { get; set; }

        public override void Draw(Painter painter)
            => CloseButton!.CircleColor = CloseButton.Look.IsHoveredOrPressed ? Theme.Current.SelectedTabCloseButton : Color.Transparent;
    }

    /// <summary>Shows a text on one line, and a close button at the right end.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name of the panel, which automation puts in front of the one of the button.</param>
    /// <param name="text">Text of the heading.</param>
    /// <returns>Whether the user pressed the button.</returns>
    public static bool PanelHeading(this Ui ui, string name, string text, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var heading = ui.Add<Heading>(Role.Group, string.Empty, file, line, Heading.Style);

        using (ui.Enter(heading, file, line))
        {
            ui.Label(text, file: file, line: line);
            ui.RowName = name;
            heading.CloseButton = ItemCloseButton.Add(ui, new LayoutStyle { MovesToEndX = true }, file, line);
        }

        return heading.CloseButton.IsClicked;
    }
}
