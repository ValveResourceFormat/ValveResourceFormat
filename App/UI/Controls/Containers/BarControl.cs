using System.Drawing;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Rows of controls above or below a list, which scroll in a window that is too low.</summary>
public static class BarControl
{
    private sealed class State : ScrollArea
    {
        public static readonly LayoutStyle Style = new()
        {
            Arrangement = Arrangement.Column,
            Width = Sizing.Grow,
            Padding = new Edges(Theme.Spacing),
            Gap = Theme.Spacing,
            ScrollsY = true,
        };

        /// <summary>Whether the list is above, and not below.</summary>
        public bool IsBelowList { get; set; }

        public override void Draw(Painter painter)
        {
            var theme = Theme.Current;
            var lineTop = IsBelowList ? Place.Top : Place.Bottom - painter.LineWidth;
            var line = Place with { Y = lineTop, Height = painter.LineWidth };

            painter.Box(Place, theme.AppMiddle);
            painter.Box(line, theme.Border);
            base.Draw(painter);
        }
    }

    /// <summary>Arranges rows of controls from top to bottom over the free width. Has the background of the tab and a line beside the list.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for automation.</param>
    /// <param name="isBelowList">Whether the list is above the bar, and not below.</param>
    public static Scope Bar(this Ui ui, string name, bool isBelowList = false, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var bar = ui.Add<State>(Role.ScrollArea, name, file, line, State.Style);
        bar.IsBelowList = isBelowList;
        bar.Update(ui);
        return ui.Enter(bar, file, line);
    }
}
