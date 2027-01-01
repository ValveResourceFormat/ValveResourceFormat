using System.Drawing;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Text;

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

        /// <summary>Whether every second row has a lighter background, from the first one on. Ignored with <see cref="ListRows.IsForReading"/>.</summary>
        public bool HasStripes { get; set; }

        /// <summary>Titles of the columns, which have the widths for the cells and the horizontal scrollbar.</summary>
        private TableHeader Header = null!;

        protected override int FocusedColumn => Rows.IsForReading ? Header.GetShownColumn(Rows.FocusedColumn) : -1;

        public override bool TakesWheel => base.TakesWheel || Header.Scrollbar.CanScroll;

        /// <summary>Right edge of the last column. Columns that fill the header count up to the scrollbar, or to the edge without one.</summary>
        protected override int RowsRight => Header.IsFilled ? base.RowsRight : Header.ColumnsRight;

        protected override int CellSpacing => TableHeaderCell.Spacing;

        protected override bool CutsMiddle(int row, int column) => Header.Cells[column].CutsMiddle;

        public void Update(Ui ui, ListRows rows, TableHeader header)
        {
            Header = header;
            Header.Scrollbar.Update(ui, IsHeld && IsBarPressed);

            if (rows.IsForReading && rows.MainPlace.MustEndDrag)
            {
                // Other content starts at the first cell
                Header.Scrollbar.ScrollTo(0);
            }

            Update(ui, rows);
        }

        protected override void ShowRow(Ui ui, int row, bool isSmooth)
        {
            base.ShowRow(ui, row, isSmooth);

            if (Rows.IsForReading)
            {
                Header.ShowColumn(ui, FocusedColumn);
            }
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
            if (Rows.IsForReading && Rows.Focused >= 0)
            {
                return PressCellKey(ui, input) || base.PressKey(ui, input);
            }

            var isSideways = input.Key is Key.Left or Key.Right && input.Modifiers == KeyModifiers.None;

            if (!isSideways || !Header.Scrollbar.CanScroll)
            {
                return base.PressKey(ui, input);
            }

            var distance = input.Key == Key.Left ? -KeyDistance : KeyDistance;
            Header.Scrollbar.MoveTo(ui, Header.Scrollbar.Offset + distance / Scale.Factor);
            return true;
        }

        /// <summary>Handles the keys that move the focus along the row or copy the focused cell.</summary>
        /// <returns>Whether the key is one of them.</returns>
        private bool PressCellKey(Ui ui, in InputEvent input)
        {
            var isCtrl = input.Modifiers == KeyModifiers.Ctrl;

            if (!isCtrl && input.Modifiers != KeyModifiers.None)
            {
                return false;
            }

            switch (input.Key)
            {
                case Key.Left:
                    var before = isCtrl ? Header.FindShownColumn(0, step: 1) : Header.FindShownColumn(FocusedColumn - 1, step: -1);
                    FocusColumn(ui, before);
                    return true;

                case Key.Right:
                    var after = isCtrl ? Header.FindShownColumn(Header.Cells.Count - 1, step: -1) : Header.FindShownColumn(FocusedColumn + 1, step: 1);
                    FocusColumn(ui, after);
                    return true;

                case Key.C or Key.Insert when isCtrl && Rows.SelectedCount < 2:
                    if (!input.IsRepeat)
                    {
                        ui.Copy(Rows.GetText(Rows.Focused, FocusedColumn));
                    }

                    return true;

                default:
                    return false;
            }
        }

        /// <summary>Moves the focus to another cell of the row, or leaves it in place with -1.</summary>
        private void FocusColumn(Ui ui, int column)
        {
            if (column >= 0)
            {
                Rows.FocusedColumn = column;
            }

            ShowFocusedRow(ui, isSmooth: true);
        }

        protected override Rectangle GetFocusPlace(Rectangle row)
        {
            if (FocusedColumn < 0)
            {
                return row;
            }

            var title = Header.Cells[FocusedColumn];

            // Rows without a scrollbar reach further than the header
            var right = Header.FindNext(title) == null ? row.Right : title.Place.Right;
            return Rectangle.FromLTRB(title.Place.Left, row.Top, right, row.Bottom);
        }

        public override void Draw(Painter painter)
        {
            if (ShowsFocusLine)
            {
                painter.Border(Place, Theme.Current.FocusedFrameLine);
            }

            Header.Scrollbar.Draw(painter, isHovered: Look.State == ControlState.Hovered);
            base.Draw(painter);

            if (!Rows.IsForReading)
            {
                DrawColumnLines(painter);
            }
        }

        /// <summary>Draws a line at the right of each column, also in the empty space below the rows.</summary>
        private void DrawColumnLines(Painter painter)
        {
            foreach (var title in Header.Cells)
            {
                if (!title.IsHidden)
                {
                    painter.Box(ContentPlace with { X = title.Place.Right - painter.LineWidth, Width = painter.LineWidth }, Theme.Current.ColumnLine);
                }
            }
        }

        /// <summary>Draws the stripe over the whole width of the list, also beside narrow columns.</summary>
        protected override void DrawFill(Painter painter, int row, Rectangle place)
        {
            // A table for reading always has stripes, from the second row on
            var isStriped = Rows.IsForReading ? row % 2 == 1 : HasStripes && row % 2 == 0;

            if (isStriped)
            {
                painter.Box(place with { X = ContentPlace.X, Width = ContentPlace.Width }, Theme.Current.AppSoft);
            }

            if (Rows.IsForReading)
            {
                DrawLines(painter, place);
            }

            base.DrawFill(painter, row, place);
        }

        /// <summary>Draws the lines below a row, at the left edge of the table and between the cells.</summary>
        private void DrawLines(Painter painter, Rectangle place)
        {
            var color = Theme.Current.Border;
            painter.Box(place with { Y = place.Bottom - painter.LineWidth, Height = painter.LineWidth }, color);
            painter.Box(place with { X = ContentPlace.X, Width = painter.LineWidth }, color);

            foreach (var title in Header.Cells)
            {
                if (!title.IsHidden && Header.CanResize(title))
                {
                    painter.Box(place with { X = title.Place.Right - painter.LineWidth, Width = painter.LineWidth }, color);
                }
            }
        }

        protected override void DrawContent(Painter painter, int row, Rectangle place)
        {
            var clip = Rectangle.Intersect(ContentPlace, Clip);

            for (var column = 0; column < Header.Cells.Count; column++)
            {
                var title = Header.Cells[column].Place;
                var cell = place with { X = title.X, Width = title.Width };

                // A hidden column has no place, and the user can make one 0 wide
                if (cell.Width > 0 && cell.Right > place.Left && cell.Left < place.Right)
                {
                    // The icon can be wider than the column
                    painter.ReplaceClip(Rectangle.Intersect(clip, cell));
                    DrawCell(painter, row, column, cell);
                }
            }

            painter.ReplaceClip(clip);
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
    /// <param name="hasStripes">Whether every second row has a lighter background, from the first one on. Ignored in a table for reading, which always has stripes.</param>
    /// <param name="isCode">Whether the cells have the font for code. Always the same for a table.</param>
    public static RowResult<T> Table<T>(this Ui ui, string name, TableRows<T> rows, bool hasStripes = false, bool isCode = false, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) where T : notnull
    {
        var style = new LayoutStyle { Width = Sizing.Grow, Height = new Sizing(Grows: true, SmallestHeight), IgnoresContent = true };

        using (ui.OpenContainer(style, file, line))
        {
            var cellFont = isCode ? TextFont.Code : TextFont.Regular;
            var header = AddHeader(ui, name, rows, cellFont, file, line);
            var list = ui.Add<State>(Role.Table, name, file, line, State.TableStyle);

            if (list.Page!.Main == header)
            {
                // ui.NextIsMain before the table means the rows
                list.Page.Main = list;
            }

            header.List = list;
            list.HasStripes = hasStripes;
            list.CellFont = cellFont;
            list.Update(ui, rows, header);

            var shownMenu = ui.GetMenu(list);

            if (shownMenu != null && rows.IsForReading)
            {
                BuildCopyMenu(ui, list, rows, shownMenu);
                shownMenu = null;
            }

            var menu = (RowMenu<T>?)shownMenu?.Target;
            return new RowResult<T>(list.Action, rows.FocusedItem, list.Button, menu);
        }
    }

    /// <summary>Builds the context menu of a table for reading. Closes the menu when the focused item has changed.</summary>
    private static void BuildCopyMenu<T>(Ui ui, State list, TableRows<T> rows, ShownMenu menu) where T : notnull
    {
        var item = ((RowMenu<T>)menu.Target!).Item;
        menu.IsTargetGone = !item.Equals(rows.FocusedItem);

        using (ui.ContextMenu())
        {
            if (ui.MenuItem("Copy row", accessKey: 'C') && !menu.IsTargetGone)
            {
                list.CopyRows(ui);
            }
        }
    }

    private static TableHeader AddHeader<T>(Ui ui, string name, TableRows<T> rows, TextFont cellFont, string file, int line) where T : notnull
    {
        var header = ui.Add<TableHeader>(Role.Group, name, file, line, TableHeader.Style);
        header.Begin();
        header.IsForReading = rows.IsForReading;

        using (ui.Enter(header, file, line))
        {
            for (var i = 0; i < rows.Columns.Length; i++)
            {
                var column = rows.Columns[i];
                var width = header.GetWidth(column);
                var hideOrder = header.GetHideOrder(column, column.HideOrder);
                var grows = width?.Grows ?? column.UsualText == null;

                using (ui.Item(column, file, line))
                using (ui.OpenContainer(new LayoutStyle { Arrangement = Arrangement.Row, HideOrder = hideOrder }, file, line))
                {
                    var cell = ui.Add<TableHeaderCell>(Role.ColumnHeader, column.Title, file, line, TableHeaderCell.GetStyle(grows));
                    cell.IsDescending = column == rows.SortedBy ? rows.IsDescending : null;
                    cell.CutsMiddle = column.CutsMiddle;
                    cell.Grows = grows;
                    cell.Update(ui, column, width?.Width, column.UsualText, cellFont, rows.IsForReading);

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
