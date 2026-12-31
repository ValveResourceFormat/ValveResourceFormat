using System.Drawing;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Rows with several columns below a header that sorts them.</summary>
public static class TableControl
{
    /// <summary>Lowest height in pixels at 100% scale, for a table inside of a scroll area.</summary>
    private const int SmallestHeight = 100;

    private sealed class State : ListControl
    {
        public static readonly LayoutStyle TableStyle = Style with { ScrollsX = true };

        /// <summary>Whether the last press was on the horizontal scrollbar.</summary>
        private bool IsBarPressed;

        /// <summary>Titles of the columns, which have the widths for the cells and the horizontal scrollbar.</summary>
        private TableHeader Header = null!;

        public override bool TakesWheel => base.TakesWheel || Header.Scrollbar.CanScroll;

        /// <summary>Right edge of the last column. Columns that fill the header count up to the scrollbar, or to the edge without one.</summary>
        protected override int RowsRight => Header.IsFilled ? base.RowsRight : Header.ColumnsRight;

        public void Update(Ui ui, ListRows rows, TableHeader header)
        {
            Header = header;
            Header.Scrollbar.Update(ui, IsHeld && IsBarPressed);
            Update(ui, rows);
        }

        public override Measurement Measure(int width) => base.Measure(width) with { SmallestWidth = Header.SmallestWidth };

        public override int ScrollContent(int contentHeight)
        {
            var offset = base.ScrollContent(contentHeight);
            Header.SetScrollbarPlace(Rectangle.FromLTRB(ContentPlace.Left, ContentPlace.Bottom, ContentPlace.Right, Place.Bottom));
            return offset;
        }

        protected override int FindColumn(int x)
        {
            var found = 0;

            for (var column = 0; column < Header.Cells.Count; column++)
            {
                var title = Header.Cells[column];

                if (!title.IsHidden && x >= title.Place.Left)
                {
                    found = column;
                }
            }

            return found;
        }

        public override bool OnInput(Ui ui, in InputEvent input)
        {
            switch (input.Kind)
            {
                case InputKind.WheelTurned when !IsHeld:
                    Header.Scrollbar.TurnSideways(ui, input);
                    return base.OnInput(ui, input);

                case InputKind.ButtonPressed:
                    var isUsed = base.OnInput(ui, input);
                    IsBarPressed = input.Button == MouseButton.Left && Header.Scrollbar.Press(ui, input.Position);
                    return isUsed || IsBarPressed;

                case InputKind.PointerMoved when IsBarPressed:
                    Header.Scrollbar.Drag(input.Position);
                    return false;

                default:
                    return base.OnInput(ui, input);
            }
        }

        protected override bool PressKey(Ui ui, in InputEvent input)
        {
            var isSideways = input.Key is Key.Left or Key.Right && input.Modifiers == KeyModifiers.None;

            if (!isSideways || !Header.Scrollbar.CanScroll)
            {
                return base.PressKey(ui, input);
            }

            var distance = input.Key == Key.Left ? -KeyDistance : KeyDistance;
            Header.Scrollbar.MoveTo(ui, Header.Scrollbar.Offset + distance / Scale.Factor);
            return true;
        }

        public override void Draw(Painter painter)
        {
            if (ShowsFocusLine)
            {
                painter.Border(Place, Theme.Current.FocusedFrameLine);
            }

            Header.Scrollbar.Draw(painter, isHovered: Look.State == ControlState.Hovered);
            base.Draw(painter);
        }

        protected override void DrawContent(Painter painter, int row, Rectangle place)
        {
            for (var column = 0; column < Header.Cells.Count; column++)
            {
                var title = Header.Cells[column].Place;
                var cell = place with { X = title.X, Width = title.Width };

                // A hidden column has no place
                if (cell.Right > place.Left && cell.Left < place.Right)
                {
                    DrawCell(painter, row, column, cell);
                }
            }
        }
    }

    /// <summary>
    /// Shows a table that takes the free space and scrolls below its header.
    /// A click on a title sorts the rows, and the view only gets the selected and opened ones.
    /// The user can change the width of each column, which stays as long as the page.
    /// </summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for automation.</param>
    /// <param name="rows">Rows of the table, which the view keeps.</param>
    public static RowResult<T> Table<T>(this Ui ui, string name, TableRows<T> rows, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) where T : notnull
    {
        var style = new LayoutStyle { Width = Sizing.Grow, Height = new Sizing(Grows: true, SmallestHeight), IgnoresContent = true };

        using (ui.OpenContainer(style, file, line))
        {
            var header = AddHeader(ui, name, rows, file, line);
            var list = ui.Add<State>(Role.Table, name, file, line, State.TableStyle);

            if (list.Page!.Main is TableHeaderCell cell && header.Cells.Contains(cell))
            {
                // ui.NextIsMain before the table means the rows
                list.Page.Main = list;
            }

            header.List = list;
            list.Update(ui, rows, header);

            RowMenu<T>? menu = ui.GetMenu(list)?.Target is T item ? new RowMenu<T>(item) : null;
            return new RowResult<T>(list.Action, rows.FocusedItem, list.Button, menu);
        }
    }

    private static TableHeader AddHeader<T>(Ui ui, string name, TableRows<T> rows, string file, int line) where T : notnull
    {
        var header = ui.Add<TableHeader>(Role.Group, name, file, line, TableHeader.Style);
        header.Begin();

        using (ui.Enter(header, file, line))
        {
            for (var i = 0; i < rows.Columns.Length; i++)
            {
                var column = rows.Columns[i];
                var width = header.GetWidth(column);
                var hideOrder = header.GetHideOrder(column.HideOrder);
                var grows = width == null && column.UsualText == null;

                using (ui.Item(column, file, line))
                using (ui.OpenContainer(new LayoutStyle { Arrangement = Arrangement.Row, HideOrder = hideOrder }, file, line))
                {
                    var cell = ui.Add<TableHeaderCell>(Role.ColumnHeader, column.Title, file, line, TableHeaderCell.GetStyle(grows));
                    cell.IsDescending = column == rows.SortedBy ? rows.IsDescending : null;
                    cell.Update(ui, column, width, column.UsualText);

                    var edge = ui.Add<TableColumnEdge>(Role.Separator, column.Title, file, line, TableColumnEdge.Style);
                    edge.Cell = cell;
                    header.Add(cell, edge, hideOrder);

                    if (cell.IsClicked || i == header.ChosenColumn)
                    {
                        rows.Sort(column);
                    }
                }
            }
        }

        return header;
    }
}
