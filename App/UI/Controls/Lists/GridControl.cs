using System.Drawing;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Rows of a table as large icons with the first cell below, in lines from left to right.</summary>
public static class GridControl
{
    private sealed class State : ListControl
    {
        /// <summary>Number of lines for a name. A short name leaves the second one empty, so that all items have the same height.</summary>
        private const int NameLineCount = 2;

        public static readonly LayoutStyle GridStyle = Style with { KeepsScrollbarSpace = true };

        private WheelNotches Notches;

        /// <summary>Visible rows that the last build of the view could read, from the layout before.</summary>
        private (int First, int Count) ReadRows;

        /// <summary>Width and height of the icons in pixels at 100% scale.</summary>
        public int ItemIconSize { get; set; }

        /// <summary>Number of steps that the wheel has turned with Ctrl, positive for larger icons. Set only for the build that returns the result.</summary>
        public int ZoomSteps { get; private set; }

        protected override int IconSize => ItemIconSize;

        protected override int FillRadius => Theme.RowRadius;

        protected override bool HasRowsBeside => true;

        public override bool ZoomsByWheel => true;

        public override int ItemsPerLine => RowsPerLine;

        /// <summary>Space between two items in pixels, which belongs to none.</summary>
        private int Gap => Scale.ToPixels(Theme.SmallSpacing);

        /// <summary>Space inside of an item, and between icon and name, in pixels.</summary>
        private int ItemPadding => Scale.ToPixels(Theme.SmallSpacing);

        /// <summary>Space around all items in pixels. At the right, it is the one of the scrollbar.</summary>
        private int Margin => Scale.ToPixels(Theme.ScrollbarWidth);

        protected override int EdgeSpace => Margin;

        /// <summary>Smallest width of an item in pixels. Small icons leave as much space for the name as a field has.</summary>
        private int SmallestItemWidth => Math.Max(Scale.ToPixels(IconSize + 2 * Theme.LargeSpacing), Theme.FieldWidth * FontSize);

        private int ItemHeight => Scale.ToPixels(IconSize) + NameLineCount * LineHeight + 3 * ItemPadding;

        protected override int MeasureRowHeight(Ui ui) => ItemHeight + Gap;

        protected override int GetRowsPerLine(int width) => Math.Max((width - Margin + Gap) / (SmallestItemWidth + Gap), 1);

        /// <summary>Leaves out the gap below the last line.</summary>
        public override Measurement Measure(int width)
        {
            var measured = base.Measure(width);
            return measured with { Height = measured.Height - Gap };
        }

        /// <summary>Gets the place of an item, which takes an equal share of the line also when the line is shorter.</summary>
        protected override Rectangle GetPlaceInLine(int column)
        {
            var lineWidth = ContentPlace.Width - Margin + Gap;
            var width = Math.Max(lineWidth / RowsPerLine - Gap, SmallestItemWidth);
            return new Rectangle(Margin + column * lineWidth / RowsPerLine, 0, width, ItemHeight);
        }

        public override bool OnInput(Ui ui, in InputEvent input)
        {
            if (input.Kind != InputKind.WheelTurned || IsHeld || !input.Modifiers.HasFlag(KeyModifiers.Ctrl))
            {
                return base.OnInput(ui, input);
            }

            ZoomSteps = Notches.Turn(input.Wheel.Y);
            return ZoomSteps != 0;
        }

        public override void ClearResult()
        {
            base.ClearResult();
            ZoomSteps = 0;
        }

        /// <summary>Updates <see cref="ReadRows"/>. Call in each build.</summary>
        public void OnRowsRead() => ReadRows = GetShownRows();

        /// <summary>Gets the visible rows, which are always one range. New content clears them until the next layout.</summary>
        private (int First, int Count) GetShownRows()
        {
            var rows = RowsPlace.ShownRows;
            return rows.Count == 0 ? default : (rows[0].Row, rows.Count);
        }

        /// <summary>Requests one more build when the view doesn't know the visible rows yet.</summary>
        public override void Animate(Ui ui)
        {
            base.Animate(ui);

            if (GetShownRows() != ReadRows)
            {
                ui.WakeAt(ui.Time);
            }
        }

        public override void Draw(Painter painter)
        {
            if (ShowsFocusLine)
            {
                painter.Border(Place, Theme.Current.FocusedFrameLine);
            }

            base.Draw(painter);
        }

        /// <summary>Draws the image or icon with the name centered below.</summary>
        protected override void DrawContent(Painter painter, int row, Rectangle place)
        {
            var iconSize = Scale.ToPixels(IconSize);
            var iconPlace = new Rectangle(place.X + (place.Width - iconSize) / 2, place.Y + ItemPadding, iconSize, iconSize);

            if (Rows.GetImage(row) is { } image)
            {
                painter.Image(iconPlace.Location, image);
            }
            else if (Rows.GetIcon(row) is { } icon)
            {
                painter.Icon(iconPlace, icon, isDisabled: !IsEnabled);
            }

            var name = ShapeText(painter, row, column: 0);
            var namePlace = Rectangle.FromLTRB(place.Left + ItemPadding, iconPlace.Bottom + ItemPadding, place.Right - ItemPadding, place.Bottom);
            var color = IsEnabled ? Theme.Current.Contrast : Theme.Current.ContrastSoft;

            // The painter sets the flag when it cuts the text
            IsCut = false;
            painter.Text(namePlace, name, FontSize, color, wraps: true, Alignment.Center, lineLimit: NameLineCount);

            if (IsCut)
            {
                RememberCutText(row, column: 0);
            }
        }
    }

    /// <summary>Shows the rows of a table as a grid of icons, which takes the free space and scrolls. Shares selection, order and place with a table of the same rows.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for automation.</param>
    /// <param name="rows">Rows with an icon each, which the view keeps.</param>
    /// <param name="iconSize">Width and height of the icons in pixels at 100% scale.</param>
    /// <param name="zoomSteps">Number of steps that the user wants the icons larger, or negative for smaller, by Ctrl and the wheel. 0 without a turn.</param>
    public static RowResult<T> Grid<T>(this Ui ui, string name, TableRows<T> rows, int iconSize, out int zoomSteps, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) where T : notnull
    {
        var grid = ui.Add<State>(Role.ListBox, name, file, line, State.GridStyle);
        zoomSteps = grid.ZoomSteps;
        grid.ItemIconSize = iconSize;
        grid.Update(ui, rows);
        grid.OnRowsRead();

        var menu = (RowMenu<T>?)ui.GetMenu(grid)?.Target;
        return new RowResult<T>(grid.Action, rows.FocusedItem, grid.Button, menu);
    }
}
