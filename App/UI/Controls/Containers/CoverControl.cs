using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Box in the middle of a view, above content that takes no input meanwhile.</summary>
public static class CoverControl
{
    /// <summary>Largest width of the box in pixels at 100% scale.</summary>
    private const int LargestWidth = 440;

    /// <summary>Shade over the whole content, which tells that it takes no input.</summary>
    private sealed class Shade : Control
    {
        public static readonly LayoutStyle Style = new()
        {
            Width = Sizing.Grow,
            Height = Sizing.Grow,
            Padding = new Edges(Theme.Spacing),
            AlignX = Alignment.Center,
            AlignY = Alignment.Center,
        };

        /// <summary>Whether the shade is above the buttons over a picture.</summary>
        public override bool IsRaised => true;

        public override void Draw(Painter painter) => painter.Box(Place, Theme.Shadow);
    }

    private sealed class Box : Control
    {
        public static readonly LayoutStyle Style = new()
        {
            Width = new Sizing(Grows: true, Largest: LargestWidth),
            Padding = new Edges(Theme.LargeSpacing),
            Gap = Theme.Spacing,
        };

        public override void Draw(Painter painter)
            => painter.PopupFrame(Place, Theme.Current.App, Theme.Current.Border, Theme.LargeRadius);
    }

    /// <summary>
    /// Arranges content from top to bottom in a box in the middle of a <see cref="Ui.Stack"/>.
    /// Build the blocked content before, inside of <see cref="Ui.Block"/>.
    /// </summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name of the box, which is the group of the controls for automation.</param>
    public static Scope Cover(this Ui ui, string name, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        ui.Enter(ui.Add<Shade>(Role.Group, string.Empty, file, line, Shade.Style), file, line);
        var content = ui.Enter(ui.Add<Box>(Role.Group, name, file, line, Box.Style), file, line);
        ui.GroupName = name;
        return content.WithOuter(1);
    }
}
