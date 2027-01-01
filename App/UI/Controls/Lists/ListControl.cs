using System.Drawing;
using System.Globalization;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Controls;

/// <summary>
/// Scrolling list with rows of the same height, or several beside each other in each line. One is selected, or several in <see cref="ListRows.SelectsSeveral"/>, or none in <see cref="ListRows.SelectsNone"/>.
/// Rows and cells are no controls. Only the visible ones are read, and drawing allocates nothing.
/// </summary>
internal abstract class ListControl : ScrollArea
{
    /// <summary>Focused row or cell as a control, for the tooltip after a key.</summary>
    private sealed class RowPart : Control
    {
        /// <summary>Whole text of the focused cell, or of the first cut one in a focused row, while <see cref="Control.IsCut"/>.</summary>
        public string CutText { get; set; } = string.Empty;

        /// <inheritdoc cref="PointedTooltip"/>
        public string? Tooltip { get; set; }

        protected override ReadOnlySpan<char> HiddenText => GetTooltip(Tooltip, IsCut, CutText);
    }

    public static readonly LayoutStyle Style = new() { Width = Sizing.Grow, Height = Sizing.Grow, IgnoresContent = true, ScrollsY = true };

    /// <summary>Longest pause between two typed letters that belong together.</summary>
    private static readonly TimeSpan TypingPause = TimeSpan.FromSeconds(1);

    /// <summary>Number of rows that are copied at once. More are joined in the background.</summary>
    private const int CopiedAtOnce = 1000;

    private readonly RowPart FocusedRow = new();

    private readonly SelectionRectangle SelectionRectangle = new();

    /// <summary>Shaped texts of the visible cells, row after row. A row is at the index modulo the number of rows that fit into the list.</summary>
    private readonly List<ShapedText?> Texts = [];

    /// <summary>Number of cells in each row.</summary>
    private int ColumnCount = 1;

    /// <summary>Font size in pixels per em.</summary>
    protected int FontSize { get; private set; }

    private bool IsWindowActive;

    /// <summary>Pointer position in pixels of the window, or null.</summary>
    private Point? Pointer;

    /// <summary>Index of the visible row under the pointer, or -1.</summary>
    private int PointedRow = -1;

    /// <summary>Column under the pointer in <see cref="PointedRow"/>.</summary>
    private int PointedColumn;

    /// <summary>Whether the text of the cell under the pointer is cut.</summary>
    private bool IsPointedCellCut;

    /// <summary>Whole text of the cell under the pointer, while <see cref="IsPointedCellCut"/>.</summary>
    private string PointedText = string.Empty;

    /// <summary>Tooltip of the row from the view, which replaces the one for a cut text. Null for none.</summary>
    private string? PointedTooltip;

    /// <summary>Row that the next layout scrolls into view, or null.</summary>
    private (Ui Ui, int Row, bool IsSmooth)? RowToShow;

    /// <summary>Whether a key or <see cref="SelectionRectangle"/> has selected other rows that the view doesn't know yet.</summary>
    private bool HasUnreportedSelection;

    /// <summary>Last value of <see cref="ListPlace.TopRow"/> that the list has scrolled to.</summary>
    private double TopRow;

    /// <summary>Number of rows beside each other in a line.</summary>
    protected int RowsPerLine { get; private set; } = 1;

    /// <summary>Text in place of the rows, or null for none.</summary>
    private ShapedText? EmptyText;

    /// <summary>Whether the text of a cell loses the middle instead of the end when it is too wide.</summary>
    protected virtual bool CutsMiddle(int row, int column) => false;

    /// <summary>Right edge of the rows in pixels of the window. What is beside them is empty space.</summary>
    protected virtual int RowsRight => ContentPlace.Right;

    /// <summary>Whether a click on empty space keeps the selection.</summary>
    protected virtual bool KeepsSelection => false;

    /// <summary>Whether the control is as high as its rows, and grows when a row opens.</summary>
    protected virtual bool FitsRows => false;

    /// <summary>Whether the list draws a line for the focus around all rows, because none has the focus.</summary>
    protected bool ShowsFocusLine => Look.HasFocusRing && Rows.Focused < 0;

    private bool IsFocusedSelected => Rows.Focused >= 0 && Rows.IsSelected(Rows.Focused);

    /// <summary>Whether the last press was the second one of a double click. Both hit the same row, or the same cell in a table for reading.</summary>
    protected bool IsDoubleClick { get; private set; }

    /// <summary>Whether the last press was on empty space, below or beside the rows.</summary>
    private bool IsEmptySpacePressed;

    /// <summary>Index of the cell that the mouse or Space has pressed last, in <see cref="ListPlace.PressedRow"/>.</summary>
    protected int PressedColumn { get; set; }

    /// <summary>Position of the last press in pixels of the window.</summary>
    protected Point PressedAt { get; private set; }

    /// <summary>Rows from the view. Null after a build that left out the list.</summary>
    public ListRows Rows { get; private set; } = null!;

    /// <summary>Scroll position, visible and pressed rows of the list.</summary>
    protected ListPlace RowsPlace { get; private set; } = null!;

    /// <summary>Height of a line of rows in pixels, with the space below.</summary>
    protected int RowHeight { get; private set; }

    /// <summary>Whether rows are beside each other, so that Left and Right go to the one before and after.</summary>
    protected virtual bool HasRowsBeside => false;

    /// <summary>Radius of the fill of a row in pixels at 100% scale.</summary>
    protected virtual int FillRadius => 0;

    protected override int KeyDistance => RowHeight;

    /// <summary>Width and height at 100% scale of the icon or check box in a row.</summary>
    protected virtual int IconSize => Theme.IconSize;

    /// <summary>Space between the icon and the text of a row in pixels at 100% scale.</summary>
    protected virtual int IconSpacing => Theme.SmallSpacing;

    /// <summary>Space between the contents of two rows in pixels at 100% scale.</summary>
    protected virtual int RowSpacing => Theme.ThinSpacing;

    /// <summary>Space at both sides of a cell in pixels at 100% scale.</summary>
    protected virtual int CellSpacing => Theme.SmallSpacing;

    /// <summary>Font of the cells, always the same one for a list.</summary>
    public TextFont CellFont { get; set; } = TextFont.Regular;

    /// <summary>Index of the cell with the focus in the focused row, or -1 when the whole row has the focus.</summary>
    protected virtual int FocusedColumn => -1;

    /// <summary>Result of the last input, until <see cref="ClearResult"/>.</summary>
    public RowAction Action { get; private set; }

    /// <summary>Mouse button that clicked for <see cref="Action"/>, or null for a key and for the mouse on empty space.</summary>
    public MouseButton? Button { get; private set; }

    public override bool TakesFocus => true;

    public override Rectangle PointerPlace => Place;

    public override Rectangle? CaretPlace => FocusedRow.Place;

    public override Control FocusedPart => FocusedRow;

    public override int PointedPart => PointedRow < 0 ? -1 : PointedRow * ColumnCount + PointedColumn;

    protected override ReadOnlySpan<char> HiddenText => GetTooltip(PointedTooltip, IsPointedCellCut, PointedText);

    /// <summary>Text of the only selected row, or the one that shows without rows.</summary>
    public override string? Value
    {
        get
        {
            if (Rows.Count == 0)
            {
                return Rows.EmptyText;
            }

            return Rows.Selected < 0 ? null : Rows.GetText(Rows.Selected);
        }
    }

    public override Rectangle PlaceToShow
    {
        get
        {
            if (Rows.Focused < 0)
            {
                return Place;
            }

            var row = GetRowPlace(Rows.Focused);
            row.Offset(0, RemainingMove);
            var visible = Rectangle.Intersect(row, ContentPlace);

            // The wheel can have scrolled the row out of view
            return visible.HasArea() ? visible : Place;
        }
    }

    public override bool TakesFocusAt(Point position) => ContentPlace.Contains(position);

    public override bool TakesButton(MouseButton button) => button is MouseButton.Left or MouseButton.Right;

    public override bool HasRows => Rows != null;

    public override void BeforeBuild()
    {
        Rows = null!;
        RowsPlace = null!;
    }

    /// <summary>Updates the list from the view. Call in each build.</summary>
    /// <param name="ui">Builder of the window.</param>
    /// <param name="rows">Rows to show.</param>
    /// <param name="place">Place from the rows, or null for <see cref="ListRows.MainPlace"/>.</param>
    public void Update(Ui ui, ListRows rows, ListPlace? place = null)
    {
        Update(ui);

        Rows = rows;
        RowsPlace = place ?? rows.MainPlace;
        IsWindowActive = ui.IsWindowActive;
        Pointer = ui.Pointer;
        FontSize = Scale.ToFontPixels(TextSize.Normal);
        Total = rows.Count;

        if (!IsHeld)
        {
            SelectionRectangle.End();
        }

        if (ColumnCount != rows.ColumnCount)
        {
            // GetTextIndex depends on the number of columns
            ColumnCount = rows.ColumnCount;
            Texts.Clear();
            IsPointedCellCut = false;
            FocusedRow.IsCut = false;
        }

        if (RowsPlace.MustEndDrag)
        {
            // The selection of the rows before is gone
            RowsPlace.MustEndDrag = false;
            SelectionRectangle.End();
            HasUnreportedSelection = false;
            IsEmptySpacePressed = false;
        }

        var rowHeight = MeasureRowHeight(ui);

        if (rowHeight != RowHeight)
        {
            RowHeight = rowHeight;
            RowsPlace.Folding.End();
        }
        else if (RowsPlace.TopRow != TopRow)
        {
            Scrollbar.Follow(GetOffset(RowsPlace.TopRow) - GetOffset(TopRow));
        }

        TopRow = RowsPlace.TopRow;
        EmptyText = null;

        if (rows.Count == 0 && rows.EmptyText is { } emptyText)
        {
            EmptyText = ui.Fonts.Shape(emptyText);
        }

        if (RowsPlace.MustShowFocused)
        {
            RowsPlace.MustShowFocused = false;

            if (rows.Focused >= 0)
            {
                ShowRow(ui, rows.Focused, isSmooth: false);
            }
        }

        if (RowsPlace.RowToShow >= 0)
        {
            ShowRow(ui, RowsPlace.RowToShow, isSmooth: true);
            RowsPlace.RowToShow = -1;
        }

        UpdateFolding(ui);
    }

    /// <summary>Goes on with the transition of opened or closed rows.</summary>
    private void UpdateFolding(Ui ui)
    {
        var folding = RowsPlace.Folding;
        var area = FitsRows ? Ui.FindArea(this) : this;

        if (ui.IsPainted)
        {
            folding.Update(ui, RowHeight, area?.ContentPlace.Height ?? int.MaxValue);
        }

        PictureHeightPart = null;

        if (!folding.IsRunning)
        {
            return;
        }

        area?.KeepOffset();

        if (FitsRows)
        {
            var height = Rows.Count * RowHeight;
            PictureHeightPart = (float)(height + folding.Shift) / height;
        }
    }

    /// <summary>Gets the distance in pixels that shows a value of <see cref="ListPlace.TopRow"/> at the top.</summary>
    private double GetOffset(double topRow)
    {
        if (topRow <= 0)
        {
            return 0;
        }

        var row = (int)topRow;
        return EdgeSpace + (row / RowsPerLine + topRow - row) * RowHeight;
    }

    /// <summary>Space above the first line and below the last one in pixels, which scrolls with the rows.</summary>
    protected virtual int EdgeSpace => 0;

    /// <summary>Measures <see cref="RowHeight"/>.</summary>
    protected virtual int MeasureRowHeight(Ui ui) => GetRowHeight(ui, IconSize, RowSpacing);

    /// <summary>Gets the number of rows that fit beside each other, at least 1.</summary>
    /// <param name="width">Width of the list in pixels, without the scrollbar.</param>
    protected virtual int GetRowsPerLine(int width) => 1;

    /// <summary>Gets the height in pixels of a row with an icon and a text.</summary>
    /// <param name="ui">Builder of the window.</param>
    /// <param name="iconSize">Height of the icon at 100% scale.</param>
    /// <param name="spacing">Space between the contents of two rows at 100% scale.</param>
    public static int GetRowHeight(Ui ui, int iconSize = Theme.IconSize, int spacing = Theme.ThinSpacing)
    {
        var lineHeight = ui.Fonts.GetLineHeight(ui.Scale.ToFontPixels(TextSize.Normal));
        return Math.Max(lineHeight, ui.Scale.ToPixels(iconSize)) + ui.Scale.ToPixels(spacing);
    }

    /// <summary>Gets the height at 100% scale of a list with a number of rows.</summary>
    /// <param name="ui">Builder of the window.</param>
    /// <param name="rowCount">Number of rows.</param>
    /// <param name="iconSize">Height of the icon in a row at 100% scale.</param>
    /// <param name="padding">Space above and below the rows at 100% scale.</param>
    /// <param name="spacing">Space between the contents of two rows at 100% scale.</param>
    protected static int GetHeight(Ui ui, int rowCount, int iconSize = Theme.IconSize, int padding = Theme.SmallSpacing, int spacing = Theme.ThinSpacing)
    {
        // Rounded up, because the rows are rounded to whole pixels at the scale of the display
        var pixels = rowCount * GetRowHeight(ui, iconSize, spacing) + 2 * ui.Scale.ToPixels(padding);
        return (int)MathF.Ceiling(pixels / ui.Scale.Factor);
    }

    public override Measurement Measure(int width)
    {
        var rowsPerLine = GetRowsPerLine(width);
        var lineCount = (Rows.Count + rowsPerLine - 1) / rowsPerLine;
        return new(0, lineCount * RowHeight + 2 * EdgeSpace);
    }

    /// <summary>Measures the width in pixels that shows the whole texts of a column in the visible rows.</summary>
    public int MeasureColumn(Ui ui, int column)
    {
        var widest = 0;

        foreach (var shown in RowsPlace.ShownRows)
        {
            var row = shown.Row;
            var text = Rows.GetText(row, column).ReplaceLineEndings(" ");
            var width = ui.Fonts.Shape(text, CellFont).Measure(FontSize, int.MaxValue).Width;

            if (column == 0 && Rows.GetIcon(row) != null)
            {
                width += Scale.ToPixels(IconSize) + Scale.ToPixels(IconSpacing);
            }

            widest = Math.Max(widest, width);
        }

        return widest + 2 * Scale.ToPixels(CellSpacing);
    }

    public override int ScrollContent(int contentHeight)
    {
        // Only here, the width is final
        RowsPerLine = GetRowsPerLine(ContentPlace.Width);

        var size = (RowHeight, RowsPerLine, ContentPlace.Height);
        var hasNewSize = size != RowsPlace.Size;
        var keptRow = RowsPlace.KeptRow;

        if (hasNewSize)
        {
            RowsPlace.Size = size;
            keptRow ??= RowsPlace.TopRow;
            Scrollbar.SetOffset(GetOffset(keptRow.Value));
        }

        base.ScrollContent(contentHeight);

        // A new size alone counts as no scrolling
        var position = hasNewSize ? ScrollPosition : (int)Math.Round(GetOffset(RowsPlace.TopRow));

        if (RowToShow is { } shown)
        {
            // A new row has a place only after the layout
            RowToShow = null;
            ScrollIntoView(shown.Ui, GetPlaceToShow(shown.Row), space: 0, shown.IsSmooth);
            base.ScrollContent(contentHeight);
        }

        if (RowsPlace.Folding.IsRunning)
        {
            Scrollbar.Show(RowsPlace.Folding.Shift);
        }

        FindShownRows();

        var scrolledRows = Math.Max(ScrollPosition - EdgeSpace, 0);
        var line = scrolledRows / RowHeight;
        TopRow = line * RowsPerLine + (double)scrolledRows / RowHeight - line;
        RowsPlace.TopRow = TopRow;
        RowsPlace.KeptRow = ScrollPosition == position ? keptRow : null;
        return ShownOffset;
    }

    /// <summary>Updates <see cref="ListPlace.ShownRows"/> together with <see cref="ScrollArea.ShownOffset"/>, because <see cref="FindRow"/> uses both.</summary>
    private void FindShownRows()
    {
        var folding = RowsPlace.Folding;
        RowsPlace.ShownRows.Clear();

        if (!folding.IsRunning)
        {
            AddShownRows(first: 0, Rows.Count, shift: 0, ContentPlace.Height);
            return;
        }

        var closedTop = folding.Below * RowHeight - ShownOffset;
        var bottom = Math.Min(closedTop + folding.Shift, ContentPlace.Height);
        AddShownRows(first: 0, folding.Below, shift: 0, bottom);

        for (var i = 0; i < folding.ClosedCount; i++)
        {
            var top = closedTop + i * RowHeight;

            if (top >= bottom)
            {
                break;
            }

            RowsPlace.ShownRows.Add(new ShownRow(Row: -1, top, Math.Min(top + RowHeight, bottom), ClosedRow: i));
        }

        AddShownRows(folding.Below, Rows.Count, folding.Shift, ContentPlace.Height);
    }

    /// <summary>Adds the visible rows of a range to <see cref="ListPlace.ShownRows"/>.</summary>
    /// <param name="first">Index of the first row.</param>
    /// <param name="end">Index after the last row.</param>
    /// <param name="shift">Distance in pixels from the final place of the rows, negative for up.</param>
    /// <param name="bottom">Bottom edge of the space for the rows, in pixels below the top of the list.</param>
    private void AddShownRows(int first, int end, int shift, int bottom)
    {
        var offset = ShownOffset - EdgeSpace - shift;
        var firstShown = Math.Max(first, offset / RowHeight * RowsPerLine);
        var endShown = Math.Min(end, (bottom + offset + RowHeight - 1) / RowHeight * RowsPerLine);

        for (var row = firstShown; row < endShown; row++)
        {
            var top = row / RowsPerLine * RowHeight - offset;
            RowsPlace.ShownRows.Add(new ShownRow(row, top, Math.Min(top + RowHeight, bottom)));
        }
    }

    /// <summary>Gets the place of a row on the screen, or beyond the edges of the list. Leaves out the transition of <see cref="ListPlace.Folding"/>.</summary>
    protected Rectangle GetRowPlace(int row) => CreateRowPlace(row, EdgeSpace + row / RowsPerLine * RowHeight - ShownOffset);

    /// <summary>Gets the place of a row, with <see cref="EdgeSpace"/> for the first and the last line.</summary>
    private Rectangle GetPlaceToShow(int row)
    {
        var place = GetRowPlace(row);
        var line = row / RowsPerLine;

        if (line == 0)
        {
            place = Rectangle.FromLTRB(place.Left, place.Top - EdgeSpace, place.Right, place.Bottom);
        }

        if (line == (Rows.Count - 1) / RowsPerLine)
        {
            place.Height += EdgeSpace;
        }

        return place;
    }

    /// <param name="row">Index of the row.</param>
    /// <param name="top">Top edge of the line in pixels below the top of the list.</param>
    private Rectangle CreateRowPlace(int row, int top)
    {
        var place = GetPlaceInLine(row % RowsPerLine);
        place.Offset(ContentPlace.X, ContentPlace.Y + top);
        return place;
    }

    /// <summary>Gets the place of a row in pixels from the upper left corner of the line. All rows have the same size.</summary>
    /// <param name="column">Number of rows before this one in the line.</param>
    protected virtual Rectangle GetPlaceInLine(int column) => new(0, 0, RowsRight - ContentPlace.X, RowHeight);

    /// <summary>Scrolls a row into view with the next layout.</summary>
    /// <param name="ui">Builder of the window.</param>
    /// <param name="row">Index of the row.</param>
    /// <param name="isSmooth">Whether to scroll in a motion.</param>
    protected virtual void ShowRow(Ui ui, int row, bool isSmooth) => RowToShow = (ui, row, isSmooth);

    /// <summary>Finds the row that the screen shows at a position, or -1. The rows can have changed since the last layout.</summary>
    protected int FindRow(Point position)
    {
        if (!ContentPlace.Contains(position))
        {
            return -1;
        }

        var y = position.Y - ContentPlace.Y;

        foreach (var shown in RowsPlace.ShownRows)
        {
            // The next row can cover the bottom of the place
            if (y < shown.Bottom && CreateRowPlace(shown.Row, shown.Top).Contains(position))
            {
                return shown.Row;
            }
        }

        return -1;
    }

    public override bool OnInput(Ui ui, in InputEvent input)
    {
        switch (input.Kind)
        {
            case InputKind.ButtonPressed:
                PressRow(input);

                // Only the left button drags the scrollbar
                return input.Button == MouseButton.Right || base.OnInput(ui, input);

            case InputKind.PointerMoved when SelectionRectangle.IsPressed:
                SelectionRectangle.MoveTo(input);
                SelectTouchedRows();
                return true;

            case InputKind.ButtonReleased when SelectionRectangle.IsDragged:
                SelectionRectangle.End();
                Report(RowAction.Selected, button: null);
                return true;

            case InputKind.KeyPressed:
                return PressKey(ui, input);

            case InputKind.KeyReleased or InputKind.ChangeRequested when HasUnreportedSelection:
                Report(RowAction.Selected, button: null);
                return true;

            case InputKind.FocusLost:
                SelectionRectangle.End();

                // The release is then no click, which would clear the selection
                IsEmptySpacePressed = false;

                if (!HasUnreportedSelection)
                {
                    return false;
                }

                Report(RowAction.Selected, button: null);
                return true;

            case InputKind.TextTyped:
                JumpToText(ui, input);
                return true;

            case InputKind.FocusGained when Rows.Focused >= 0:
                ShowRow(ui, Rows.Focused, isSmooth: true);
                return false;

            default:
                return base.OnInput(ui, input);
        }
    }

    /// <summary>Remembers the row under a pressed button, for the click with the release.</summary>
    protected virtual void PressRow(in InputEvent input)
    {
        var row = FindRow(input.Position);
        var column = FindColumn(input.Position.X);

        // Both presses of a double click must hit the same row, or the same cell in a table for reading
        var isElsewhere = input.IsDoubleClick && !IsPressed(row, column);

        RowsPlace.PressedRow = isElsewhere ? -1 : row;
        PressedColumn = column;
        RowsPlace.IsTouched |= row >= 0;
        PressedAt = input.Position;

        // With rows of which none shows, the rows have changed since the last layout
        var isLaidOut = RowsPlace.ShownRows.Count > 0 || Rows.Count == 0;
        IsEmptySpacePressed = row < 0 && isLaidOut && ContentPlace.Contains(input.Position);
        IsDoubleClick = input.IsDoubleClick;
        SelectionRectangle.End();

        if (Rows.SelectsSeveral && input.Button == MouseButton.Left && IsEmptySpacePressed)
        {
            SelectionRectangle.Press(input.Position, ContentPlace, ShownOffset);
        }
    }

    /// <summary>Whether the last press was on a row, and with <see cref="ListRows.IsForReading"/> also on the same cell. False once the rows were replaced.</summary>
    protected bool IsPressed(int row, int column)
        => row >= 0 && row == RowsPlace.PressedRow && (column == PressedColumn || !Rows.IsForReading);

    /// <summary>Selects the rows that <see cref="SelectionRectangle"/> touches.</summary>
    private void SelectTouchedRows()
    {
        var place = SelectionRectangle.GetPlace(ContentPlace, ShownOffset);
        var firstColumn = 0;

        while (firstColumn < RowsPerLine && GetPlaceInLine(firstColumn).Right <= place.Left)
        {
            firstColumn++;
        }

        var endColumn = firstColumn;

        while (endColumn < RowsPerLine && GetPlaceInLine(endColumn).Left < place.Right)
        {
            endColumn++;
        }

        var space = RowHeight - GetPlaceInLine(0).Height;
        var firstLine = Math.Max(place.Top - EdgeSpace + space, 0) / RowHeight;
        var endLine = Math.Max(place.Bottom - EdgeSpace + RowHeight - 1, 0) / RowHeight;

        var block = Rectangle.FromLTRB(firstColumn, firstLine, endColumn, endLine);
        Rows.SelectTouched(block, RowsPerLine, SelectionRectangle.OpensDown(place), SelectionRectangle.OpensRight(place));
        HasUnreportedSelection = true;
    }

    /// <summary>Scrolls while the pointer is dragged above or below the rows, and selects the ones that come into view.</summary>
    public override void Animate(Ui ui)
    {
        if (!SelectionRectangle.IsDragged)
        {
            return;
        }

        var speed = SelectionRectangle.GetScrollSpeed(ContentPlace, ui.Scale);

        if (speed != 0)
        {
            Scrollbar.ScrollOn(ui, speed);
        }

        SelectTouchedRows();
    }

    /// <summary>Clicks a row. On empty space, clears the selection, and opens the menu there if there is one.</summary>
    public override void OnClick(Ui ui, in InputEvent input)
    {
        var row = FindRow(input.Position);

        if (row >= 0)
        {
            var column = FindColumn(input.Position.X);

            if (!IsPressed(row, column))
            {
                return;
            }

            Rows.FocusedColumn = column;

            if (input.Button == MouseButton.Right)
            {
                // The right button never opens the row, also on an arrow and with a double click
                SelectForMenu(row);
                Report(RowAction.Selected, input.Button);
                OpenMenu(new Rectangle(input.Position, Size.Empty), isByKey: false);
                return;
            }

            ClickRow(ui, row, input);
            return;
        }

        if (IsEmptySpacePressed && ContentPlace.Contains(input.Position) && !KeepsSelection)
        {
            if (input.Button == MouseButton.Right && Rows.GetEmptySpaceMenuTarget() is { } target)
            {
                OpenEmptySpaceMenu(target, input.Position, isByKey: false);
                return;
            }

            Rows.ClearSelection();
            Report(RowAction.Selected, button: null);
        }
    }

    /// <summary>Clears the selection, and opens the context menu of the empty space.</summary>
    /// <param name="target">Result of <see cref="ListRows.GetEmptySpaceMenuTarget"/>.</param>
    /// <param name="position">Position in pixels of the window.</param>
    /// <param name="isByKey">Whether a key opens the menu.</param>
    private void OpenEmptySpaceMenu(object target, Point position, bool isByKey)
    {
        Rows.ClearSelection();
        Report(RowAction.Selected, button: null);
        Page!.OpenMenu(this, new Rectangle(position, Size.Empty), isByKey, target);
    }

    /// <summary>Focuses the row of a menu, and selects only that one unless it is selected already.</summary>
    private void SelectForMenu(int row)
    {
        if (Rows.IsSelected(row))
        {
            Rows.MoveFocus(row);
        }
        else
        {
            Rows.SelectRow(row);
        }
    }

    /// <summary>Handles a click on a row, after the press on the same one.</summary>
    protected virtual void ClickRow(Ui ui, int row, in InputEvent input)
    {
        // Modifiers change nothing in a list with one selected row
        var modifiers = Rows.SelectsSeveral ? input.Modifiers : KeyModifiers.None;
        var isCtrl = modifiers.HasFlag(KeyModifiers.Ctrl);

        // Don't scroll to a row that is cut at the edge, or a second click would hit another one
        if (modifiers.HasFlag(KeyModifiers.Shift))
        {
            Rows.SelectRangeTo(row, keepsOthers: isCtrl);
        }
        else if (!isCtrl)
        {
            Rows.SelectRow(row);
        }
        else if (IsDoubleClick)
        {
            // The first click has added or removed the row
            Rows.MoveFocus(row);
        }
        else
        {
            Rows.ToggleRow(row);
        }

        if (IsDoubleClick)
        {
            OpenRow(ui, row, MouseButton.Left);
        }
        else
        {
            Report(RowAction.Selected, MouseButton.Left);
        }
    }

    /// <summary>Opens the context menu of the focused row, unless there is none.</summary>
    /// <param name="anchor">Place in pixels of the window that the menu opens beside. Empty at the pointer.</param>
    /// <param name="isByKey">Whether a key opens the menu.</param>
    private void OpenMenu(Rectangle anchor, bool isByKey)
    {
        if (Rows.HasRowMenu(Rows.Focused))
        {
            Page!.OpenMenu(this, anchor, isByKey, Rows.GetMenuTarget(Rows.Focused));
        }
    }

    /// <summary>Opens the context menu below the focused row, and scrolls to the row.</summary>
    private void OpenMenuByKey(Ui ui)
    {
        ShowRow(ui, Rows.Focused, isSmooth: true);

        // A row out of view scrolls only as far as the edge, so the menu opens there
        var place = GetRowPlace(Rows.Focused);
        place.Y = Math.Max(Math.Min(place.Y, ContentPlace.Bottom - place.Height), ContentPlace.Top);
        OpenMenu(place, isByKey: true);
    }

    /// <summary>Handles a double click on the focused row, or Enter.</summary>
    /// <param name="ui">Builder of the window.</param>
    /// <param name="row">Index of the row.</param>
    /// <param name="button">Button of the double click, or null for a key.</param>
    protected virtual void OpenRow(Ui ui, int row, MouseButton? button) => Report(RowAction.Opened, button);

    /// <summary>Tells the view what happened to the focused row.</summary>
    /// <param name="action">Action of the user.</param>
    /// <param name="button">Button of the click on a row, or null for a key and for the mouse on empty space.</param>
    protected void Report(RowAction action, MouseButton? button)
    {
        HasUnreportedSelection = false;
        Action = action;
        Button = button;
    }

    /// <returns>Whether the list uses the key.</returns>
    protected virtual bool PressKey(Ui ui, in InputEvent input)
    {
        if (input.IsMenuKey)
        {
            if (input.IsRepeat)
            {
                return true;
            }

            if (IsFocusedSelected)
            {
                OpenMenuByKey(ui);
            }
            else if (Rows.SelectedCount == 0 && Rows.GetEmptySpaceMenuTarget() is { } target)
            {
                OpenEmptySpaceMenu(target, ContentPlace.Location, isByKey: true);
            }

            return true;
        }

        if (input.Modifiers == KeyModifiers.Ctrl)
        {
            return PressCtrlKey(ui, input);
        }

        // Shift changes nothing in a list with one selected row
        var usedModifiers = Rows.SelectsSeveral ? KeyModifiers.Shift | KeyModifiers.Ctrl : KeyModifiers.Shift;

        if ((input.Modifiers & ~usedModifiers) != 0 || Rows.Count == 0)
        {
            return false;
        }

        if (FindRowOfKey(input.Key) is { } row)
        {
            // Up in the first row and Down in the last one select nothing, as in Windows
            if (IsArrow(input.Key) && FindRowToSelect(row) == Rows.Focused)
            {
                ShowFocusedRow(ui, isSmooth: false);
            }
            else
            {
                SelectByKey(ui, row, IsSmoothKey(input), input.Modifiers);
            }

            return true;
        }

        if (Rows.Focused < 0)
        {
            return false;
        }

        var selectsRange = input.Modifiers == KeyModifiers.Shift && Rows.SelectsSeveral;
        var selectsRow = input.Modifiers == KeyModifiers.None || !Rows.SelectsSeveral;

        // A space can also belong to the typed text
        if (input.Key == Key.Space && (selectsRow || selectsRange) && !IsTyping(input.Time))
        {
            if (!input.IsRepeat)
            {
                SelectFocusedRow(selectsRange);
            }

            return true;
        }

        if (input.Key != Key.Enter || !Rows.OpensRows || input.Modifiers.HasFlag(KeyModifiers.Ctrl))
        {
            return false;
        }

        if (!input.IsRepeat)
        {
            Rows.SelectRow(Rows.Focused);
            OpenRow(ui, Rows.Focused, button: null);
        }

        return true;
    }

    /// <summary>Selects the focused row, and keeps the other selected ones where the list can have several.</summary>
    /// <param name="isRange">Whether to select only the rows from the start of the range to the focused one.</param>
    private void SelectFocusedRow(bool isRange)
    {
        if (isRange)
        {
            Rows.SelectRangeTo(Rows.Focused, keepsOthers: false);
        }
        else if (Rows.IsSelected(Rows.Focused))
        {
            return;
        }
        else if (Rows.SelectsSeveral)
        {
            Rows.ToggleRow(Rows.Focused);
        }
        else
        {
            Rows.SelectRow(Rows.Focused);
        }

        Report(RowAction.Selected, button: null);
    }

    /// <summary>Finds the row that a key goes to from the focused one, which can be beyond the first or last. Null for any other key.</summary>
    private int? FindRowOfKey(Key key)
    {
        var page = Math.Max(ContentPlace.Height / RowHeight - 1, 1);

        return key switch
        {
            Key.Left when HasRowsBeside => Rows.Focused - 1,
            Key.Right when HasRowsBeside => Rows.Focused + 1,
            Key.Up => FindRowInLine(-1),
            Key.Down => FindRowInLine(1),
            Key.PageUp => FindRowInLine(-page),
            Key.PageDown => FindRowInLine(page),
            Key.Home => 0,
            Key.End => Rows.Count - 1,
            _ => null,
        };
    }

    /// <summary>Finds the row some lines below the focused one. Rows beside each other stay in the column, and a shorter last line leads to the last row.</summary>
    /// <param name="distance">Number of lines, negative for up.</param>
    private int FindRowInLine(int distance)
    {
        var line = Rows.Focused / RowsPerLine;
        var lastLine = (Rows.Count - 1) / RowsPerLine;
        var nextLine = Math.Clamp(line + distance, 0, lastLine);
        return Math.Min(Rows.Focused + (nextLine - line) * RowsPerLine, Rows.Count - 1);
    }

    /// <summary>Whether a key goes to the next row in one direction.</summary>
    private static bool IsArrow(Key key) => key is Key.Left or Key.Right or Key.Up or Key.Down;

    /// <summary>Whether to scroll in a motion to the row of a key. A held key and small steps go at once.</summary>
    private static bool IsSmoothKey(in InputEvent input) => !input.IsRepeat && !IsArrow(input.Key);

    /// <summary>Handles a key with only Ctrl. The page keys are left to the tabs.</summary>
    private bool PressCtrlKey(Ui ui, in InputEvent input)
    {
        var selectsSeveral = Rows.SelectsSeveral && Rows.Count > 0;

        switch (input.Key)
        {
            case Key.C or Key.Insert when Rows.SelectedCount > 0:
                if (!input.IsRepeat)
                {
                    CopyRows(ui);
                }

                return true;

            case Key.A when selectsSeveral:
                Rows.SelectAll();
                Report(RowAction.Selected, button: null);
                return true;

            case Key.Space when Rows.TogglesRows && Rows.Count > 0:
                if (!input.IsRepeat)
                {
                    Rows.ToggleRow(Rows.Focused);
                    Report(RowAction.Selected, button: null);
                }

                return true;

            case Key.Up or Key.Down or Key.Left or Key.Right or Key.Home or Key.End when selectsSeveral && FindRowOfKey(input.Key) is { } row:
                SelectByKey(ui, row, IsSmoothKey(input), input.Modifiers);
                return true;

            case Key.Up or Key.Down or Key.Home or Key.End:
                return ScrollByKey(ui, input.Key);

            default:
                return false;
        }
    }

    /// <summary>Copies the texts of the selected rows. At least one row must be selected.</summary>
    public void CopyRows(Ui ui)
    {
        var joinTexts = Rows.ReadCopiedText();

        if (Rows.SelectedCount > CopiedAtOnce && Page!.Jobs is { } jobs)
        {
            ui.CopyLater(joinTexts, jobs);
        }
        else
        {
            ui.Copy(joinTexts());
        }
    }

    /// <summary>Finds the closest row to select when there are fewer rows or the row is a header.</summary>
    private int FindRowToSelect(int row)
    {
        var step = row < Rows.Focused ? -1 : 1;
        return Rows.SkipHeaders(Math.Clamp(row, 0, Rows.Count - 1), step);
    }

    /// <summary>Scrolls to the focused row, and shows the tooltip of a cut text there.</summary>
    protected void ShowFocusedRow(Ui ui, bool isSmooth)
    {
        ShowRow(ui, Rows.Focused, isSmooth);
        ui.Layers.Tooltip.FollowFocus(ui);
    }

    /// <summary>Goes to a row, or to the closest one when there are fewer rows or the row is a header. The view gets the last selection when the key is released.</summary>
    /// <param name="ui">Builder of the window.</param>
    /// <param name="row">Index of the row.</param>
    /// <param name="isSmooth">Whether to scroll in a motion.</param>
    /// <param name="modifiers">Shift to select a range, and only Ctrl to move the focus alone. Changes nothing in a list with one selected row.</param>
    protected void SelectByKey(Ui ui, int row, bool isSmooth, KeyModifiers modifiers = KeyModifiers.None)
    {
        row = FindRowToSelect(row);

        if (Rows.SelectsNone)
        {
            Rows.MoveFocus(row);
        }
        else if (!Rows.SelectsSeveral || modifiers == KeyModifiers.None)
        {
            HasUnreportedSelection |= row != Rows.Selected;
            Rows.SelectRow(row);
        }
        else if (modifiers == KeyModifiers.Ctrl)
        {
            Rows.MoveFocus(row);
        }
        else
        {
            HasUnreportedSelection = true;
            Rows.SelectRangeTo(row, keepsOthers: modifiers.HasFlag(KeyModifiers.Ctrl));
        }

        ShowFocusedRow(ui, isSmooth);
    }

    /// <summary>Whether a letter at this time continues <see cref="ListPlace.TypedText"/>.</summary>
    protected bool IsTyping(TimeSpan time) => RowsPlace.TypedText.Length > 0 && time - RowsPlace.TypedTime <= TypingPause;

    /// <summary>Selects the next row that starts with the typed text. The same letter again goes on from a selected row, and from the focused one in <see cref="ListRows.SelectsNone"/>.</summary>
    private void JumpToText(Ui ui, in InputEvent input)
    {
        var typed = IsTyping(input.Time) ? RowsPlace.TypedText + input.Text : input.Text!;
        RowsPlace.TypedText = typed;
        RowsPlace.TypedTime = input.Time;

        var isOneLetter = !typed.AsSpan().ContainsAnyExcept(typed[0]);
        var prefix = isOneLetter ? typed.AsSpan(0, 1) : typed;
        var goesOn = isOneLetter && (IsFocusedSelected || Rows.SelectsNone);
        var first = goesOn ? Rows.Focused + 1 : Math.Max(Rows.Focused, 0);
        var row = Rows.Find(prefix, first);

        if (row >= 0)
        {
            SelectByKey(ui, row, isSmooth: true);
        }
    }

    public override bool OnRowAction(Ui ui, ControlAction action, int row)
    {
        switch (action)
        {
            case ControlAction.ScrollIntoView:
                ShowRow(ui, row, isSmooth: true);
                return true;

            case ControlAction.Select:
                ShowRow(ui, row, isSmooth: true);
                Rows.SelectRow(row);
                Report(RowAction.Selected, MouseButton.Left);
                return true;

            case ControlAction.Toggle when Rows.SelectsSeveral:
                ShowRow(ui, row, isSmooth: true);
                Rows.ToggleRow(row);
                Report(RowAction.Selected, MouseButton.Left);
                return true;

            case ControlAction.Open:
                ShowRow(ui, row, isSmooth: true);
                Rows.SelectRow(row);
                OpenRow(ui, row, MouseButton.Left);
                return true;

            case ControlAction.Menu when Rows.HasRowMenu(row):
                SelectForMenu(row);
                Report(RowAction.Selected, MouseButton.Right);
                OpenMenuByKey(ui);
                return true;

            default:
                return false;
        }
    }

    public override RowEntry DescribeRow(int row)
    {
        var place = GetRowPlace(row);
        place.Offset(0, RemainingMove);
        var visible = Rectangle.Intersect(place, Rectangle.Intersect(ContentPlace, Clip));

        // A new empty array would make the entries of the same row unequal
        string[] cells = ColumnCount > 1 ? new string[ColumnCount - 1] : [];

        for (var i = 0; i < cells.Length; i++)
        {
            cells[i] = Rows.GetText(row, i + 1);
        }

        return new RowEntry(row, Rows.GetText(row))
        {
            Cells = cells,
            Description = Rows.GetTooltip(row),
            IsSelected = Rows.IsSelected(row),
            IsFocused = row == Rows.Focused,
            Bounds = visible.HasArea() ? visible : null,
        };
    }

    public override void ClearResult()
    {
        Action = RowAction.None;
        Button = null;
    }

    public override void Draw(Painter painter)
    {
        DrawScrollbar(painter);
        painter.ClipTo(ContentPlace);

        PointedRow = -1;
        IsPointedCellCut = false;
        PointedTooltip = null;
        FocusedRow.IsCut = false;
        FocusedRow.Tooltip = null;
        FocusedRow.SetPlace(Rectangle.Empty, Rectangle.Empty, Rectangle.Empty);

        while (Texts.Count < RowsPlace.ShownRows.Count * ColumnCount)
        {
            Texts.Add(null);
        }

        foreach (var shown in RowsPlace.ShownRows)
        {
            DrawRow(painter, shown);
        }

        if (SelectionRectangle.IsDragged)
        {
            var place = SelectionRectangle.GetPlace(ContentPlace, ShownOffset);
            place.Offset(ContentPlace.X, ContentPlace.Y - ShownOffset);
            painter.Box(place, Theme.Current.SelectedRow);
            painter.Border(place, Theme.Current.Accent);
        }

        if (EmptyText != null)
        {
            DrawEmptyText(painter, EmptyText);
        }

        IsCut = false;
    }

    /// <summary>Draws the text in place of the rows, in the middle below the top.</summary>
    protected virtual void DrawEmptyText(Painter painter, ShapedText text)
    {
        var height = LineHeight + Scale.ToPixels(Theme.Spacing);
        painter.CenteredText(ContentPlace with { Height = height }, text, FontSize, Theme.Current.ContrastSoft);
    }

    private void DrawRow(Painter painter, ShownRow shown)
    {
        var place = CreateRowPlace(shown.Row, shown.Top);
        var visible = place with { Height = Math.Min(shown.Bottom - shown.Top, place.Height) };

        if (visible.Height < place.Height)
        {
            painter.ReplaceClip(Rectangle.Intersect(visible, Rectangle.Intersect(ContentPlace, Clip)));
        }

        if (shown.ClosedRow >= 0)
        {
            DrawContent(painter, Rows.Count + shown.ClosedRow, place);
        }
        else
        {
            DrawRow(painter, shown.Row, place, visible);
        }

        painter.ReplaceClip(Rectangle.Intersect(ContentPlace, Clip));
    }

    /// <param name="painter">Painter of the control.</param>
    /// <param name="row">Index of the row.</param>
    /// <param name="place">Place of the whole row.</param>
    /// <param name="visible">Part of the place that no other row covers.</param>
    private void DrawRow(Painter painter, int row, Rectangle place, Rectangle visible)
    {
        if (Look.IsHoveredOrPressed && IsPointed(visible))
        {
            PointedRow = row;
            PointedColumn = FindColumn(Pointer!.Value.X);
            PointedTooltip = GetCellTooltip(row, PointedColumn);
        }

        DrawFill(painter, row, place);

        if (row == Rows.Focused)
        {
            var focusPlace = GetFocusPlace(place);
            FocusedRow.SetPlace(focusPlace, focusPlace, Rectangle.Intersect(ContentPlace, Clip));
            FocusedRow.Tooltip = GetCellTooltip(row, FocusedColumn);

            // The fill shows the focus of the only selected row, but not which cell has the focus
            if (Look.HasFocusRing && (row != Rows.Selected || FocusedColumn >= 0))
            {
                painter.Border(focusPlace, Theme.Current.FocusedFrameLine, radius: FillRadius);
            }
        }

        DrawContent(painter, row, place);
    }

    /// <summary>Gets the place of the focused cell, or of the whole row.</summary>
    /// <param name="row">Place of the row.</param>
    protected virtual Rectangle GetFocusPlace(Rectangle row) => row;

    /// <summary>Finds the column at a position in pixels of the window.</summary>
    protected virtual int FindColumn(int x) => 0;

    /// <summary>Gets the tooltip of a cell, which replaces the one for a cut text. Null for none.</summary>
    protected virtual string? GetCellTooltip(int row, int column) => Rows.GetTooltip(row);

    /// <summary>Whether the pointer is over the visible part of a place in the list.</summary>
    protected bool IsPointed(Rectangle place) => Pointer is { } position && place.Contains(position) && ContentPlace.Contains(position);

    /// <summary>Whether a click would use the row under the pointer. Only while the row is drawn.</summary>
    protected bool IsHighlighted(int row) => row == PointedRow && (!IsHeld || row == RowsPlace.PressedRow);

    /// <summary>Gets the look of an enabled cell that is a button. Only while the row is drawn.</summary>
    protected ControlState GetButtonState(int row, int column)
    {
        var isPointed = row == PointedRow && column == PointedColumn;

        // Space presses the button without the pointer
        if (Look.State == ControlState.Pressed && IsPressed(row, column) && (isPointed || !IsHeld))
        {
            return ControlState.Pressed;
        }

        return isPointed && !IsHeld ? ControlState.Hovered : ControlState.Normal;
    }

    /// <summary>Draws the background of a row that is selected or under the pointer.</summary>
    protected virtual void DrawFill(Painter painter, int row, Rectangle place)
    {
        var theme = Theme.Current;

        if (Rows.IsSelected(row))
        {
            var hasFocus = IsFocused && IsWindowActive;
            var fill = hasFocus ? theme.SelectedRow : theme.UnfocusedRow;
            painter.Box(place, fill, FillRadius);
        }
        else if (IsHighlighted(row))
        {
            painter.Box(place, theme.HoveredRow, FillRadius);
        }
    }

    /// <summary>Draws all cells of a row.</summary>
    protected virtual void DrawContent(Painter painter, int row, Rectangle place) => DrawCell(painter, row, column: 0, place);

    /// <summary>Draws the text of a cell, behind the icon of the row in the first column.</summary>
    protected void DrawCell(Painter painter, int row, int column, Rectangle place)
    {
        var space = Scale.ToPixels(CellSpacing);
        var left = place.X + space;

        if (column == 0 && Rows.GetIcon(row) is { } icon)
        {
            var iconSize = Scale.ToPixels(IconSize);
            painter.Icon(new Rectangle(left, place.Y + (place.Height - iconSize) / 2, iconSize, iconSize), icon, isDisabled: !IsEnabled);
            left += iconSize + Scale.ToPixels(IconSpacing);
        }

        var shaped = ShapeText(painter, row, column);
        var lineHeight = shaped.Font.GetLineHeight(FontSize);
        var top = place.Y + (place.Height - lineHeight) / 2;
        var text = Rectangle.FromLTRB(left, top, place.Right - space, top + lineHeight);
        var color = IsEnabled ? Theme.Current.Contrast : Theme.Current.ContrastSoft;

        // The painter sets the flag when it cuts the text
        IsCut = false;

        var cut = CutsMiddle(row, column) ? TextCut.Middle : TextCut.End;
        painter.CutText(text, shaped, FontSize, color, cut);

        if (IsCut)
        {
            RememberCutText(row, column);
        }
    }

    /// <summary>Draws the text of a cell in the middle, for a button.</summary>
    protected void DrawCenteredCell(Painter painter, int row, int column, Rectangle place, Color color)
        => painter.CenteredText(place, ShapeText(painter, row, column), FontSize, color);

    /// <summary>Gets the tooltip of the view, else the whole text of a cut cell. Empty for none.</summary>
    private static ReadOnlySpan<char> GetTooltip(string? tooltip, bool isCut, string cutText)
    {
        if (tooltip != null)
        {
            return tooltip;
        }

        return isCut ? cutText : default;
    }

    /// <summary>Lets the tooltips of the pointer and the focus show the whole text of a cell.</summary>
    protected void RememberCutText(int row, int column)
    {
        if (row == PointedRow && column == PointedColumn)
        {
            IsPointedCellCut = true;
            PointedText = Rows.GetText(row, column, PointedText);
        }

        var hasFocus = row == Rows.Focused && (FocusedColumn < 0 || column == FocusedColumn);

        if (hasFocus && !FocusedRow.IsCut)
        {
            FocusedRow.IsCut = true;
            FocusedRow.CutText = Rows.GetText(row, column, FocusedRow.CutText);
        }
    }

    /// <summary>Shapes the text of a cell. Creates no objects while the same rows show.</summary>
    protected ShapedText ShapeText(Painter painter, int row, int column)
    {
        var text = new DefaultInterpolatedStringHandler(0, 0, CultureInfo.InvariantCulture);
        Rows.AppendText(row, column, ref text);

        var index = GetTextIndex(row, column);
        var shaped = Shape(painter, text.Text, Texts[index]);
        Texts[index] = shaped;

        // Returns the rented buffer
        text.Clear();
        return shaped;
    }

    /// <summary>Shapes a text as one line, with a space for each line break.</summary>
    /// <inheritdoc cref="Painter.Shape"/>
    private ShapedText Shape(Painter painter, ReadOnlySpan<char> text, ShapedText? last)
    {
        if (!text.ContainsAny('\r', '\n'))
        {
            return painter.Shape(text, last, CellFont);
        }

        var line = new DefaultInterpolatedStringHandler(0, 0, CultureInfo.InvariantCulture);
        var separator = string.Empty;

        foreach (var part in text.EnumerateLines())
        {
            line.AppendLiteral(separator);
            line.AppendFormatted(part);
            separator = " ";
        }

        var shaped = painter.Shape(line.Text, last, CellFont);

        // Returns the rented buffer
        line.Clear();
        return shaped;
    }

    private int GetTextIndex(int row, int column) => row % (Texts.Count / ColumnCount) * ColumnCount + column;
}
