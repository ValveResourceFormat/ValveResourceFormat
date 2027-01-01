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

        /// <summary>Reason why the buttons of all rows are disabled, or null while they are enabled.</summary>
        public string? ButtonsDisabledReason { get; set; }

        /// <summary>Whether the pointer is over an enabled button in the last picture.</summary>
        private bool IsButtonPointed;

        /// <summary>Titles of the columns, which have the widths for the cells and the horizontal scrollbar.</summary>
        private TableHeader Header = null!;

        protected override int FocusedColumn => Rows.IsForReading ? Header.GetShownColumn(Rows.FocusedColumn) : -1;

        public override bool TakesWheel => base.TakesWheel || Header.Scrollbar.CanScroll;

        /// <summary>Right edge of the last column. Columns that fill the header count up to the scrollbar, or to the edge without one.</summary>
        protected override int RowsRight => Header.IsFilled ? base.RowsRight : Header.ColumnsRight;

        protected override int CellSpacing => TableHeaderCell.Spacing;

        public override PointerShape PointerShape => IsButtonPointed ? PointerShape.Hand : PointerShape.Arrow;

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

                case InputKind.KeyReleased when input.Key == Key.Space && ui.Focus.IsSpaceHeld:
                    ui.Focus.IsSpaceHeld = false;

                    // Another key or other rows have ended the press
                    return IsPressed(Rows.Focused, FocusedColumn) && PressButton(Rows.Focused, FocusedColumn, button: null);

                default:
                    return base.OnInput(ui, input);
            }
        }

        protected override void PressRow(in InputEvent input)
        {
            base.PressRow(input);

            // A double click presses a button once
            if (Header.Cells[PressedColumn].IsButton && (input.Button != MouseButton.Left || input.IsDoubleClick))
            {
                RowsPlace.PressedRow = -1;
            }
        }

        public override void OnClick(Ui ui, in InputEvent input)
        {
            var row = FindRow(input.Position);
            var column = FindColumn(input.Position.X);

            if (Header.Cells[column].IsButton && IsPressed(row, column))
            {
                PressButton(row, column, input.Button);
                return;
            }

            base.OnClick(ui, input);
        }

        /// <summary>Selects only the row, and reports the press of the button in it. Does nothing while the buttons are disabled.</summary>
        /// <param name="row">Index of the row.</param>
        /// <param name="column">Index of the column of buttons.</param>
        /// <param name="button">Mouse button, or null for a key.</param>
        private bool PressButton(int row, int column, MouseButton? button)
        {
            if (ButtonsDisabledReason != null)
            {
                return false;
            }

            Rows.SelectRow(row);
            Rows.FocusedColumn = column;
            Report(RowAction.Pressed, button);
            return true;
        }

        protected override void OpenRow(Ui ui, int row, MouseButton? button)
        {
            if (!Rows.IsForReading || Header.Cells[FocusedColumn].IsLink)
            {
                base.OpenRow(ui, row, button);
            }
            else
            {
                Report(RowAction.Selected, button);
            }
        }

        public override bool OnRowAction(Ui ui, ControlAction action, int row)
        {
            switch (action)
            {
                case ControlAction.Open when Rows.IsForReading:
                    var link = Header.Cells.FindIndex(static cell => cell.IsLink);

                    if (link < 0)
                    {
                        return false;
                    }

                    Rows.FocusedColumn = link;
                    return base.OnRowAction(ui, action, row);

                case ControlAction.Press:
                    var button = Header.Cells.FindIndex(static cell => cell.IsButton);

                    if (button < 0 || !PressButton(row, button, MouseButton.Left))
                    {
                        return false;
                    }

                    ShowRow(ui, row, isSmooth: true);
                    return true;

                default:
                    return base.OnRowAction(ui, action, row);
            }
        }

        public override RowEntry DescribeRow(int row)
        {
            var hasButton = Header.Cells.Exists(static cell => cell.IsButton);
            return base.DescribeRow(row) with { ButtonDisabledReason = hasButton ? ButtonsDisabledReason : null };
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

        /// <summary>Handles the keys that move the focus along the row, and those that copy, open or press the focused cell.</summary>
        /// <returns>Whether the key is one of them.</returns>
        private bool PressCellKey(Ui ui, in InputEvent input)
        {
            var isCtrl = input.Modifiers == KeyModifiers.Ctrl;

            if (!isCtrl && input.Modifiers != KeyModifiers.None)
            {
                return false;
            }

            var focused = Header.Cells[FocusedColumn];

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
                    if (!input.IsRepeat && !focused.IsButton)
                    {
                        ui.Copy(Rows.GetText(Rows.Focused, FocusedColumn));
                    }

                    return true;

                case Key.Enter when !isCtrl && focused.IsLink:
                    if (!input.IsRepeat)
                    {
                        Rows.SelectRow(Rows.Focused);
                        OpenRow(ui, Rows.Focused, button: null);
                    }

                    return true;

                case Key.Enter when !isCtrl && focused.IsButton:
                    if (!input.IsRepeat)
                    {
                        PressButton(Rows.Focused, FocusedColumn, button: null);
                    }

                    return true;

                // A space can also belong to the typed text
                case Key.Space when !isCtrl && focused.IsButton && !IsTyping(input.Time):
                    if (!input.IsRepeat)
                    {
                        RowsPlace.PressedRow = Rows.Focused;
                        PressedColumn = FocusedColumn;
                        ui.Focus.IsSpaceHeld = true;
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

            return GetCellPlace(row, Header.Cells[FocusedColumn]);
        }

        /// <summary>Gets the place of a cell. The last one in rows without a scrollbar reaches further than the header.</summary>
        /// <param name="row">Place of the row.</param>
        /// <param name="title">Title of the column.</param>
        private Rectangle GetCellPlace(Rectangle row, TableHeaderCell title)
        {
            var right = Header.FindNext(title) == null ? row.Right : title.Place.Right;
            return Rectangle.FromLTRB(title.Place.Left, row.Top, right, row.Bottom);
        }

        protected override string? GetCellTooltip(int row, int column)
        {
            if (ButtonsDisabledReason != null && column >= 0 && Header.Cells[column].IsButton)
            {
                return ButtonsDisabledReason;
            }

            return base.GetCellTooltip(row, column);
        }

        public override void Draw(Painter painter)
        {
            if (ShowsFocusLine)
            {
                painter.Border(Place, Theme.Current.FocusedFrameLine);
            }

            Header.Scrollbar.Draw(painter, isHovered: Look.State == ControlState.Hovered);
            IsButtonPointed = false;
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
                if (!title.IsHidden && Header.HasLineAfter(title))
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
                var title = Header.Cells[column];
                var cell = place with { X = title.Place.X, Width = title.Place.Width };

                // A hidden column has no place, and the user can make one 0 wide
                if (cell.Width <= 0 || cell.Right <= place.Left || cell.Left >= place.Right)
                {
                    continue;
                }

                if (title.IsButton)
                {
                    painter.ReplaceClip(clip);
                    DrawButton(painter, row, column, GetCellPlace(place, title));
                    continue;
                }

                // The icon can be wider than the column
                painter.ReplaceClip(Rectangle.Intersect(clip, cell));
                DrawCell(painter, row, column, cell);
            }

            painter.ReplaceClip(clip);
        }

        /// <summary>Draws a button, which looks like any cell until the pointer is over it.</summary>
        private void DrawButton(Painter painter, int row, int column, Rectangle cell)
        {
            var theme = Theme.Current;
            var isDisabled = !IsEnabled || ButtonsDisabledReason != null;
            var state = isDisabled ? ControlState.Disabled : GetButtonState(row, column);

            // Leave out the lines of the table
            var place = cell with { Width = cell.Width - painter.LineWidth, Height = cell.Height - painter.LineWidth };

            if (state != ControlState.Normal)
            {
                painter.ButtonFrame(place, new ControlLook(state));
            }

            if (Look.HasFocusRing && row == Rows.Focused && column == FocusedColumn)
            {
                painter.Border(place, theme.FocusedFrameLine, radius: Theme.FrameRadius);
            }

            IsButtonPointed |= state is ControlState.Hovered or ControlState.Pressed;
            var textColor = isDisabled ? theme.DisabledButtonText : theme.Contrast;
            DrawCenteredCell(painter, row, column, cell, textColor);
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
    /// <param name="buttonsDisabledReason">Tooltip that says why the buttons in all rows are disabled, or null while they are enabled.</param>
    public static RowResult<T> Table<T>(this Ui ui, string name, TableRows<T> rows, bool hasStripes = false, bool isCode = false, string? buttonsDisabledReason = null, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0) where T : notnull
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
            list.ButtonsDisabledReason = buttonsDisabledReason;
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
                    cell.IsLink = column.IsLink;
                    cell.IsButton = column.IsButton;
                    cell.Update(ui, column, width?.Width, column.UsualText, cellFont, rows.IsForReading);

                    TableColumnEdge? edge = null;

                    if (!column.IsButton)
                    {
                        edge = ui.Add<TableColumnEdge>(Role.Separator, column.Title, file, line, TableColumnEdge.Style);
                        edge.Cell = cell;
                    }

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
