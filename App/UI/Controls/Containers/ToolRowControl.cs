using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Row of controls above a list or tree, which never wraps.</summary>
public static class ToolRowControl
{
    private sealed class State : Control
    {
        public static readonly LayoutStyle Style = new()
        {
            Arrangement = Arrangement.Row,
            Width = Sizing.Grow,
            Padding = new Edges(Theme.Spacing),
            Gap = Theme.SmallSpacing,
            AlignY = Alignment.Center,
        };

        /// <summary>Whether the upper left corner of the content below is round.</summary>
        public bool RoundsContent { get; set; }

        public override void Draw(Painter painter)
        {
            painter.Box(Place, Theme.Current.AppMiddle);

            // The corner would shine through the shade of a cover
            if (RoundsContent && !IsBlocked)
            {
                painter.RoundCornersBelow(Place, Theme.Current.AppMiddle, Theme.LargeRadius, isOnlyLeft: true);
            }
        }
    }

    /// <summary>
    /// Arranges controls from left to right over the free width, on the background of the tab.
    /// In a narrow row, those with <see cref="Ui.NextHideOrder"/> go. Each row with a button has the same height.
    /// </summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for automation.</param>
    /// <param name="roundsContent">Whether the upper left corner of the content below is round, for content beside a panel.</param>
    public static Scope ToolRow(this Ui ui, string name, bool roundsContent = false, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var row = ui.Add<State>(Role.Group, name, file, line, State.Style);
        row.RoundsContent = roundsContent;
        return ui.Enter(row, file, line);
    }
}
