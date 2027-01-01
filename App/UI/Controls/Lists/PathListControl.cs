using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Framed list of file paths, of which one can be selected.</summary>
public static class PathListControl
{
    /// <summary>Number of rows that show without scrolling.</summary>
    private const int VisibleRowCount = 7;

    private sealed class State : ListControl
    {
        public static LayoutStyle GetStyle(Ui ui) => Style with
        {
            Height = Sizing.Fixed(GetHeight(ui, VisibleRowCount)),
            Padding = new Edges(Theme.SmallSpacing),
        };

        protected override bool CutsMiddle(int row, int column) => true;

        public override void Draw(Painter painter)
        {
            var theme = Theme.Current;
            var line = ShowsFocusLine ? theme.FocusedFrameLine : theme.Border;

            painter.Box(Place, theme.AppMiddle, Theme.FrameRadius);
            painter.Border(Place, line, radius: Theme.FrameRadius);
            base.Draw(painter);
        }
    }

    /// <summary>Shows paths in a list with a fixed height, which takes a share of the free width. A long path is cut in the middle.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for automation.</param>
    /// <param name="paths">Paths as rows, which the view keeps.</param>
    public static void PathList(this Ui ui, string name, TextRows paths, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        => ui.Add<State>(Role.ListBox, name, file, line, State.GetStyle(ui)).Update(ui, paths);
}
