using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Box with round corners around a heading and what belongs to it, for a page of short texts.</summary>
public static class CardControl
{
    private sealed class State : Control
    {
        public static readonly LayoutStyle Style = new()
        {
            Arrangement = Arrangement.Column,
            Width = Sizing.Grow,
            Padding = new Edges(Theme.Spacing + Theme.SmallSpacing),
            Gap = Theme.Spacing,
        };

        public override void Draw(Painter painter) => painter.Box(Place, Theme.Current.AppSoft, Theme.LargeRadius);
    }

    /// <summary>Arranges content from top to bottom below a heading, over the free width.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="heading">Heading, which is also the group of the controls for automation.</param>
    public static Scope Card(this Ui ui, string heading, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var scope = ui.Enter(ui.Add<State>(Role.Group, string.Empty, file, line, State.Style), file, line);
        ui.GroupName = heading;
        ui.Label(heading, TextSize.Large, wraps: true, isBold: true);
        return scope;
    }
}
