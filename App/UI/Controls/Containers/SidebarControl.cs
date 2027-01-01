using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Column of a sidebar, and the title above.</summary>
public static class SidebarControl
{
    private sealed class Title : Control
    {
        public static readonly LayoutStyle Style = new()
        {
            Arrangement = Arrangement.Row,
            Width = Sizing.Grow,
            Padding = new Edges(Theme.Spacing),
            Gap = Theme.Spacing,
            AlignY = Alignment.Center,
        };

        public override void Draw(Painter painter)
        {
            var lineHeight = Scale.ToPixels(Theme.ThinSpacing);
            painter.Box(Place with { Y = Place.Bottom - lineHeight, Height = lineHeight }, Theme.Current.Accent);
        }
    }

    /// <summary>Shows the icon and name of a file above the scrolling part of a sidebar, with a line below.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="icon">Icon of the file.</param>
    /// <param name="name">Name of the file, on one line.</param>
    public static void SidebarTitle(this Ui ui, Icon icon, string name, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var title = ui.Add<Title>(Role.Group, string.Empty, file, line, Title.Style);

        using (ui.Enter(title, file, line))
        {
            ui.Icon(icon, Theme.IconSize, file, line);
            ui.Label(name, file: file, line: line);
        }
    }

    /// <summary>Arranges groups and controls from top to bottom. Buttons and check boxes that are not in a row are as wide as the sidebar.</summary>
    public static Scope Sidebar(this Ui ui, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var column = ui.Column(hasSpacing: true, file: file, line: line);
        ui.FillsWidth = true;
        return column;
    }

    /// <summary>Adds more space between two parts of a <see cref="Sidebar"/> that have no title.</summary>
    public static void SidebarGap(this Ui ui, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        using (ui.OpenContainer(new LayoutStyle { Height = Sizing.Fixed(Theme.SmallSpacing) }, file, line))
        {
        }
    }
}
