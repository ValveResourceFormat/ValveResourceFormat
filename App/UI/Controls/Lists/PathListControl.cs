using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Controls;

/// <summary>List of file paths in a <see cref="SectionPageControl.PageSection"/>, of which one can be selected.</summary>
public static class PathListControl
{
    /// <summary>Largest number of rows that show without scrolling.</summary>
    private const int LargestRowCount = 8;

    /// <summary>Space between the icons of two rows in pixels at 100% scale.</summary>
    private const int IconDistance = 10;

    private sealed class State : ListControl
    {
        protected override int IconSize => Theme.TitleBarIconSize;

        protected override int IconSpacing => Theme.Spacing;

        protected override int RowSpacing => IconDistance;

        protected override int CellSpacing => Theme.LargeSpacing;

        public static LayoutStyle GetStyle(Ui ui, int rowCount)
        {
            var shownCount = Math.Clamp(rowCount, 1, LargestRowCount);
            return Style with { Height = Sizing.Fixed(GetHeight(ui, shownCount, Theme.TitleBarIconSize, padding: 0, IconDistance)) };
        }

        protected override bool CutsMiddle(int row, int column) => true;

        /// <summary>Draws the text where the first path would be.</summary>
        protected override void DrawEmptyText(Painter painter, ShapedText text)
        {
            var place = ContentPlace;
            var height = text.Font.GetLineHeight(FontSize);
            place.Inflate(-Scale.ToPixels(CellSpacing), 0);
            painter.Text(place.CenterY(height), text, FontSize, Theme.Current.ContrastSoft);
        }

        public override void Draw(Painter painter)
        {
            if (ShowsFocusLine)
            {
                painter.Border(Place, Theme.Current.FocusedFrameLine);
            }

            base.Draw(painter);
        }
    }

    /// <summary>Shows paths in a list as high as its rows, which takes the free width. Many paths scroll, and a long one is cut in the middle.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for automation.</param>
    /// <param name="paths">Paths as rows, which the view keeps.</param>
    public static void PathList(this Ui ui, string name, TextRows paths, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        => ui.Add<State>(Role.ListBox, name, file, line, State.GetStyle(ui, paths.Count)).Update(ui, paths);
}
