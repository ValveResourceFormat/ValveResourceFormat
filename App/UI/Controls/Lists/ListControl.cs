using System.Drawing;
using System.Globalization;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Controls;

/// <summary>
/// Scrolling list with rows of the same height. One is selected, or several in <see cref="ListRows.SelectsSeveral"/>.
/// Rows and cells are no controls. Only the visible ones are read, and drawing allocates nothing.
/// </summary>
internal abstract class ListControl : ScrollArea
{
    /// <summary>Focused row as a control, for the tooltip after a key.</summary>
    private sealed class RowPart(ListControl list) : Control
    {
        /// <summary>Column of the first text that is cut, while <see cref="Control.IsCut"/>.</summary>
        public int CutColumn { get; set; }

        protected override ReadOnlySpan<char> HiddenText => IsCut ? list.GetShownText(list.Rows.Focused, CutColumn) : default;
    }

    public static readonly LayoutStyle Style = new() { Width = Sizing.Grow, Height = Sizing.Grow, IgnoresContent = true, ScrollsY = true };

    /// <summary>Longest pause between two typed letters that belong together.</summary>
    private static readonly TimeSpan TypingPause = TimeSpan.FromSeconds(1);

    /// <summary>Number of rows that are copied at once. More are joined in the background.</summary>
    private const int CopiedAtOnce = 1000;

    private readonly RowPart FocusedRow;

    private readonly SelectionRectangle SelectionRectangle = new();

    /// <summary>Last copy of many rows, which a newer copy cancels, or null.</summary>
    private Job? Copying;

    /// <summary>Shaped texts of the visible cells, row after row. A row is at the index modulo the number of rows that fit into the list.</summary>
    private readonly List<ShapedText?> Texts = [];

    /// <summary>Number of cells in each row.</summary>
    private int ColumnCount = 1;

    /// <summary>Font size in pixels per em.</summary>
    private int FontSize;

    private bool IsWindowActive;

    /// <summary>Pointer position in pixels of the window, or null.</summary>
    private Point? Pointer;

    /// <summary>Index of the visible row under the pointer, or -1.</summary>
    private int PointedRow = -1;

    /// <summary>Column under the pointer in <see cref="PointedRow"/>.</summary>
    private int PointedColumn;

    /// <summary>Whether the text of the cell under the pointer is cut.</summary>
    private bool IsPointedCellCut;

    /// <summary>Rows that the next layout scrolls into view, or null.</summary>
    private (Ui Ui, int First, int Count, bool IsSmooth)? RowsToShow;

    /// <summary>Whether a key or <see cref="SelectionRectangle"/> has selected other rows that the view doesn't know yet.</summary>
    private bool HasUnreportedSelection;

    /// <summary>Last value of <see cref="ListPlace.TopRow"/> that the list has scrolled to.</summary>
    private double TopRow;

    /// <summary>Text in place of the rows, or null for none.</summary>
    private ShapedText? EmptyText;

    /// <summary>Whether the text of a row loses the middle instead of the end when it is too wide.</summary>
    protected virtual bool CutsMiddle(int row) => false;

    /// <summary>Right edge of the rows in pixels of the window. What is beside them is empty space.</summary>
    protected virtual int RowsRight => ContentPlace.Right;

    /// <summary>Whether a click on empty space keeps the selection.</summary>
    protected virtual bool KeepsSelection => false;

    /// <summary>Whether the list draws a line for the focus around all rows, because none has the focus.</summary>
    protected bool ShowsFocusLine => Look.HasFocusRing && Rows.Focused < 0;

    private bool IsFocusedSelected => Rows.Focused >= 0 && Rows.IsSelected(Rows.Focused);

    /// <summary>Whether the last press was the second one of a double click on the same row.</summary>
    private bool IsDoubleClick;

    /// <summary>Whether the last press was on empty space, below or beside the rows.</summary>
    private bool IsEmptySpacePressed;

    /// <summary>Position of the last press in pixels of the window.</summary>
    protected Point PressedAt { get; private set; }

    /// <summary>Rows from the view. Null after a build that left out the list.</summary>
    public ListRows Rows { get; private set; } = null!;

    /// <summary>Scroll position, visible and pressed rows of the list.</summary>
    protected ListPlace RowsPlace { get; private set; } = null!;

    /// <summary>Height of a row in pixels.</summary>
    protected int RowHeight { get; private set; }

    protected override int KeyDistance => RowHeight;

    /// <summary>Result of the last input, until <see cref="ClearResult"/>.</summary>
    public RowAction Action { get; private set; }

    /// <summary>Mouse button that clicked for <see cref="Action"/>, or null for a key and for the mouse on empty space.</summary>
    public MouseButton? Button { get; private set; }

    protected ListControl()
    {
        FocusedRow = new RowPart(this);
    }

    public override bool TakesFocus => true;

    public override Rectangle PointerPlace => Place;

    public override Rectangle? CaretPlace => FocusedRow.Place;

    public override Control FocusedPart => FocusedRow;

    public override int PointedPart => PointedRow < 0 ? -1 : PointedRow * ColumnCount + PointedColumn;

    protected override ReadOnlySpan<char> HiddenText => IsPointedCellCut ? GetShownText(PointedRow, PointedColumn) : default;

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

        var rowHeight = GetRowHeight(ui);

        if (rowHeight != RowHeight)
        {
            // Another scale can round the height of a row, so keep the first row in place and not the pixels
            RowHeight = rowHeight;
            Scrollbar.SetOffset(RowsPlace.TopRow * rowHeight);
        }
        else if (RowsPlace.TopRow != TopRow)
        {
            Scrollbar.Follow((RowsPlace.TopRow - TopRow) * rowHeight);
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
                ShowRows(ui, rows.Focused, count: 1, isSmooth: false);
            }
        }
    }

    /// <summary>Gets the height in pixels of a row with an icon and a text.</summary>
    public static int GetRowHeight(Ui ui)
    {
        var lineHeight = ui.Fonts.GetLineHeight(ui.Scale.ToFontPixels(TextSize.Normal));
        return Math.Max(lineHeight, ui.Scale.ToPixels(Theme.IconSize)) + ui.Scale.ToPixels(Theme.ThinSpacing);
    }

    /// <summary>Gets the height at 100% scale of a list with a number of rows and <see cref="Theme.SmallSpacing"/> around them.</summary>
    protected static int GetHeight(Ui ui, int rowCount)
    {
        // Rounded up, because the rows are rounded to whole pixels at the scale of the display
        var pixels = rowCount * GetRowHeight(ui) + 2 * ui.Scale.ToPixels(Theme.SmallSpacing);
        return (int)MathF.Ceiling(pixels / ui.Scale.Factor);
    }

    public override Measurement Measure(int width) => new(0, Rows.Count * RowHeight);

    /// <summary>Measures the width in pixels that shows the whole texts of a column in the visible rows.</summary>
    public int MeasureColumn(Ui ui, int column)
    {
        var space = Scale.ToPixels(Theme.SmallSpacing);
        var widest = 0;

        foreach (var row in RowsPlace.ShownRows)
        {
            var text = Rows.GetText(row, column).ReplaceLineEndings(" ");
            var width = ui.Fonts.Shape(text).Measure(FontSize, int.MaxValue).Width;

            if (column == 0 && Rows.GetIcon(row) != null)
            {
                width += Scale.ToPixels(Theme.IconSize) + space;
            }

            widest = Math.Max(widest, width);
        }

        return widest + 2 * space;
    }

    public override int ScrollContent(int contentHeight)
    {
        base.ScrollContent(contentHeight);

        if (RowsToShow is { } rows)
        {
            // New rows have a place only after the layout
            RowsToShow = null;
            var place = GetRowPlace(rows.First) with { Height = rows.Count * RowHeight };
            ScrollIntoView(rows.Ui, place, space: 0, rows.IsSmooth);
            base.ScrollContent(contentHeight);
        }

        FindShownRows();
        TopRow = (double)ScrollPosition / RowHeight;
        RowsPlace.TopRow = TopRow;
        return ShownOffset;
    }

    /// <summary>Updates <see cref="ListPlace.ShownRows"/> together with <see cref="ScrollArea.ShownOffset"/>, because <see cref="FindRow"/> uses both.</summary>
    private void FindShownRows()
    {
        var bottom = ShownOffset + ContentPlace.Height;
        var end = Math.Min((bottom + RowHeight - 1) / RowHeight, Rows.Count);

        RowsPlace.ShownRows.Clear();

        for (var row = ShownOffset / RowHeight; row < end; row++)
        {
            RowsPlace.ShownRows.Add(row);
        }
    }

    /// <summary>Gets the place of a row on the screen, or beyond the edges of the list.</summary>
    protected Rectangle GetRowPlace(int row)
        => new(ContentPlace.X, ContentPlace.Y + row * RowHeight - ShownOffset, RowsRight - ContentPlace.X, RowHeight);

    /// <summary>Scrolls rows into view with the next layout. When not all fit, the first ones show.</summary>
    /// <param name="ui">Builder of the window.</param>
    /// <param name="first">Index of the first row.</param>
    /// <param name="count">Number of rows.</param>
    /// <param name="isSmooth">Whether to scroll in a motion.</param>
    protected void ShowRows(Ui ui, int first, int count, bool isSmooth) => RowsToShow = (ui, first, count, isSmooth);

    /// <summary>Finds the row that the screen shows at a position, or -1. The rows can have changed since the last layout.</summary>
    protected int FindRow(Point position)
    {
        if (!ContentPlace.Contains(position) || position.X >= RowsRight)
        {
            return -1;
        }

        var row = (position.Y - ContentPlace.Y + ShownOffset) / RowHeight;
        var index = row - ShownOffset / RowHeight;
        return index < RowsPlace.ShownRows.Count ? RowsPlace.ShownRows[index] : -1;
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

            case InputKind.KeyReleased when HasUnreportedSelection:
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
                ShowRows(ui, Rows.Focused, count: 1, isSmooth: true);
                return false;

            default:
                return base.OnInput(ui, input);
        }
    }

    private void PressRow(in InputEvent input)
    {
        var row = FindRow(input.Position);

        // Both presses of a double click must hit the same row, also when the list has scrolled between them
        var hasScrolled = input.IsDoubleClick && row != RowsPlace.PressedRow;

        RowsPlace.PressedRow = hasScrolled ? -1 : row;
        RowsPlace.IsTouched |= row >= 0;
        PressedAt = input.Position;

        // Without shown rows, the rows have changed since the last layout
        IsEmptySpacePressed = row < 0 && RowsPlace.ShownRows.Count > 0 && ContentPlace.Contains(input.Position);
        IsDoubleClick = input.IsDoubleClick;
        SelectionRectangle.End();

        if (Rows.SelectsSeveral && input.Button == MouseButton.Left && IsEmptySpacePressed)
        {
            SelectionRectangle.Press(input.Position, ContentPlace, ShownOffset);
        }
    }

    /// <summary>Selects the rows that <see cref="SelectionRectangle"/> touches.</summary>
    private void SelectTouchedRows()
    {
        var place = SelectionRectangle.GetPlace(ContentPlace, ShownOffset);
        var first = Math.Min(place.Top / RowHeight, Rows.Count);
        var end = Math.Min((place.Bottom + RowHeight - 1) / RowHeight, Rows.Count);

        if (ContentPlace.X + place.Left >= RowsRight)
        {
            end = first;
        }

        Rows.SelectTouched(first, end - first, SelectionRectangle.OpensDown(place));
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

    /// <summary>Clicks a row, or clears the selection on empty space.</summary>
    public override void OnClick(Ui ui, in InputEvent input)
    {
        var row = FindRow(input.Position);

        if (row >= 0)
        {
            if (row != RowsPlace.PressedRow)
            {
                return;
            }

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
            Rows.ClearSelection();
            Report(RowAction.Selected, button: null);
        }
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
        if (Rows.GetMenuTarget(Rows.Focused) is { } target)
        {
            Page!.OpenMenu(this, anchor, isByKey, target);
        }
    }

    /// <summary>Opens the context menu below the focused row, and scrolls to the row.</summary>
    private void OpenMenuByKey(Ui ui)
    {
        ShowRows(ui, Rows.Focused, count: 1, isSmooth: true);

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
    private void Report(RowAction action, MouseButton? button)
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
            if (IsFocusedSelected && !input.IsRepeat)
            {
                OpenMenuByKey(ui);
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
            SelectByKey(ui, row, IsSmoothKey(input), input.Modifiers);
            return true;
        }

        if (input.Key != Key.Enter || input.Modifiers.HasFlag(KeyModifiers.Ctrl) || Rows.Focused < 0)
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

    /// <summary>Finds the row that a key goes to from the focused one, which can be beyond the first or last. Null for any other key.</summary>
    private int? FindRowOfKey(Key key)
    {
        var page = Math.Max(ContentPlace.Height / RowHeight - 1, 1);

        return key switch
        {
            Key.Up => Rows.Focused - 1,
            Key.Down => Rows.Focused + 1,
            Key.PageUp => Rows.Focused - page,
            Key.PageDown => Rows.Focused + page,
            Key.Home => 0,
            Key.End => Rows.Count - 1,
            _ => null,
        };
    }

    /// <summary>Whether to scroll in a motion to the row of a key. A held key and small steps go at once.</summary>
    private static bool IsSmoothKey(in InputEvent input) => !input.IsRepeat && input.Key is not (Key.Up or Key.Down);

    /// <summary>Handles a key with only Ctrl. The page keys are left to the tabs.</summary>
    private bool PressCtrlKey(Ui ui, in InputEvent input)
    {
        var selectsSeveral = Rows.SelectsSeveral && Rows.Count > 0;

        switch (input.Key)
        {
            case Key.C when Rows.SelectedCount > 0:
                if (!input.IsRepeat)
                {
                    CopyRows(ui);
                }

                return true;

            case Key.A when selectsSeveral:
                Rows.SelectAll();
                Report(RowAction.Selected, button: null);
                return true;

            case Key.Space when selectsSeveral:
                if (!input.IsRepeat)
                {
                    Rows.ToggleRow(Rows.Focused);
                    Report(RowAction.Selected, button: null);
                }

                return true;

            case Key.Up or Key.Down or Key.Home or Key.End when selectsSeveral:
                SelectByKey(ui, FindRowOfKey(input.Key)!.Value, IsSmoothKey(input), input.Modifiers);
                return true;

            case Key.Up or Key.Down or Key.Home or Key.End:
                return ScrollByKey(ui, input.Key);

            default:
                return false;
        }
    }

    /// <summary>Copies the texts of the selected rows.</summary>
    private void CopyRows(Ui ui)
    {
        var joinTexts = Rows.ReadCopiedText();
        Copying?.Cancel();

        if (Rows.SelectedCount > CopiedAtOnce && Page!.Jobs is { } jobs)
        {
            Copying = jobs.Start("Copy rows", async job => ui.Copy(await job.Run(joinTexts)));
        }
        else
        {
            ui.Copy(joinTexts());
        }
    }

    /// <summary>Goes to a row, or to the closest one when there are fewer rows or the row is a header. The view gets the last selection when the key is released.</summary>
    /// <param name="ui">Builder of the window.</param>
    /// <param name="row">Index of the row.</param>
    /// <param name="isSmooth">Whether to scroll in a motion.</param>
    /// <param name="modifiers">Shift to select a range, and only Ctrl to move the focus alone. Changes nothing in a list with one selected row.</param>
    protected void SelectByKey(Ui ui, int row, bool isSmooth, KeyModifiers modifiers = KeyModifiers.None)
    {
        var step = row < Rows.Focused ? -1 : 1;
        row = Rows.SkipHeaders(Math.Clamp(row, 0, Rows.Count - 1), step);

        if (!Rows.SelectsSeveral || modifiers == KeyModifiers.None)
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

        ShowRows(ui, row, count: 1, isSmooth);
        ui.Layers.Tooltip.FollowFocus(ui);
    }

    /// <summary>Whether a letter at this time continues <see cref="ListPlace.TypedText"/>.</summary>
    protected bool IsTyping(TimeSpan time) => RowsPlace.TypedText.Length > 0 && time - RowsPlace.TypedTime <= TypingPause;

    /// <summary>Selects the next row that starts with the typed text. The same letter again goes on from a selected row.</summary>
    private void JumpToText(Ui ui, in InputEvent input)
    {
        var typed = IsTyping(input.Time) ? RowsPlace.TypedText + input.Text : input.Text!;
        RowsPlace.TypedText = typed;
        RowsPlace.TypedTime = input.Time;

        var isOneLetter = !typed.AsSpan().ContainsAnyExcept(typed[0]);
        var prefix = isOneLetter ? typed.AsSpan(0, 1) : typed;
        var goesOn = isOneLetter && IsFocusedSelected;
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
                ShowRows(ui, row, count: 1, isSmooth: true);
                return true;

            case ControlAction.Select:
                ShowRows(ui, row, count: 1, isSmooth: true);
                Rows.SelectRow(row);
                Report(RowAction.Selected, MouseButton.Left);
                return true;

            case ControlAction.Open:
                ShowRows(ui, row, count: 1, isSmooth: true);
                Rows.SelectRow(row);
                OpenRow(ui, row, MouseButton.Left);
                return true;

            case ControlAction.Menu when Rows.GetMenuTarget(row) != null:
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
        FocusedRow.IsCut = false;
        FocusedRow.SetPlace(Rectangle.Empty, Rectangle.Empty, Rectangle.Empty);

        while (Texts.Count < RowsPlace.ShownRows.Count * ColumnCount)
        {
            Texts.Add(null);
        }

        foreach (var row in RowsPlace.ShownRows)
        {
            DrawRow(painter, row, GetRowPlace(row));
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
            painter.CenteredText(ContentPlace with { Height = RowHeight }, EmptyText, FontSize, Theme.Current.ContrastSoft);
        }

        IsCut = false;
    }

    private void DrawRow(Painter painter, int row, Rectangle place)
    {
        var isPointed = Look.IsHoveredOrPressed && IsPointed(place);
        DrawFill(painter, row, place, isPointed);

        if (isPointed)
        {
            PointedRow = row;
            PointedColumn = FindColumn(Pointer!.Value.X);
        }

        if (row == Rows.Focused)
        {
            FocusedRow.SetPlace(place, place, Rectangle.Intersect(ContentPlace, Clip));

            // The fill shows the focus of the only selected row
            if (row != Rows.Selected && Look.HasFocusRing)
            {
                painter.Border(place, Theme.Current.FocusedFrameLine);
            }
        }

        DrawContent(painter, row, place);
    }

    /// <summary>Finds the column at a position in pixels of the window.</summary>
    protected virtual int FindColumn(int x) => 0;

    /// <summary>Whether the pointer is over the visible part of a place in the list.</summary>
    protected bool IsPointed(Rectangle place) => Pointer is { } position && place.Contains(position) && ContentPlace.Contains(position);

    /// <summary>Draws the background of a row that is selected or under the pointer.</summary>
    protected virtual void DrawFill(Painter painter, int row, Rectangle place, bool isPointed)
    {
        var theme = Theme.Current;

        if (Rows.IsSelected(row))
        {
            var hasFocus = IsFocused && IsWindowActive;
            var fill = hasFocus ? theme.SelectedRow : theme.UnfocusedRow;
            painter.Box(place, fill);
        }
        else if (isPointed && (!IsHeld || row == RowsPlace.PressedRow))
        {
            painter.Box(place, theme.HoveredRow);
        }
    }

    /// <summary>Draws all cells of a row.</summary>
    protected virtual void DrawContent(Painter painter, int row, Rectangle place) => DrawCell(painter, row, column: 0, place);

    /// <summary>Draws the text of a cell, behind the icon of the row in the first column.</summary>
    protected void DrawCell(Painter painter, int row, int column, Rectangle place)
    {
        var space = Scale.ToPixels(Theme.SmallSpacing);
        var left = place.X + space;

        if (column == 0 && Rows.GetIcon(row) is { } icon)
        {
            var iconSize = Scale.ToPixels(Theme.IconSize);
            painter.Icon(new Rectangle(left, place.Y + (place.Height - iconSize) / 2, iconSize, iconSize), icon);
            left += iconSize + space;
        }

        var top = place.Y + (place.Height - LineHeight) / 2;
        var text = Rectangle.FromLTRB(left, top, place.Right - space, top + LineHeight);
        var shaped = ShapeText(painter, row, column);

        // The painter sets the flag when it cuts the text
        IsCut = false;

        if (CutsMiddle(row))
        {
            painter.MiddleCutText(text, shaped, FontSize, Theme.Current.Contrast);
        }
        else
        {
            painter.Text(text, shaped, FontSize, Theme.Current.Contrast);
        }

        if (IsCut)
        {
            RememberCutText(row, column);
        }
    }

    /// <summary>Lets the tooltips of the pointer and the focus show the whole text of a cell.</summary>
    private void RememberCutText(int row, int column)
    {
        IsPointedCellCut |= row == PointedRow && column == PointedColumn;

        if (row == Rows.Focused && !FocusedRow.IsCut)
        {
            FocusedRow.IsCut = true;
            FocusedRow.CutColumn = column;
        }
    }

    private ShapedText ShapeText(Painter painter, int row, int column)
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
    private static ShapedText Shape(Painter painter, ReadOnlySpan<char> text, ShapedText? last)
    {
        if (!text.ContainsAny('\r', '\n'))
        {
            return painter.Shape(text, last);
        }

        var line = new DefaultInterpolatedStringHandler(0, 0, CultureInfo.InvariantCulture);
        var separator = string.Empty;

        foreach (var part in text.EnumerateLines())
        {
            line.AppendLiteral(separator);
            line.AppendFormatted(part);
            separator = " ";
        }

        var shaped = painter.Shape(line.Text, last);

        // Returns the rented buffer
        line.Clear();
        return shaped;
    }

    private int GetTextIndex(int row, int column) => row % (Texts.Count / ColumnCount) * ColumnCount + column;

    /// <summary>Gets the whole text of a cell that was painted last.</summary>
    private ReadOnlySpan<char> GetShownText(int row, int column) => Texts[GetTextIndex(row, column)]!.Text;
}
