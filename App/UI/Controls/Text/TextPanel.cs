using System.Drawing;
using System.Globalization;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Syntax;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Text of a <see cref="TextViewerControl"/> with line numbers and scrollbars, which the user reads, selects and copies.</summary>
internal sealed class TextPanel : Control
{
    /// <summary>Length of a text that is copied at once. A longer one is joined in the background.</summary>
    private const int CopiedAtOnce = 1_000_000;

    /// <summary>Longest selection that becomes the text to find.</summary>
    private const int LongestFoundText = 1000;

    /// <summary>Smallest number of cells in a row of lines that wrap. A narrower viewer scrolls sideways.</summary>
    private const int SmallestRow = 16;

    private readonly TextLayout Layout = new();

    /// <summary>State that belongs to <see cref="Document"/>. Null before the first build.</summary>
    private ShownDocument Shown = null!;

    /// <summary>Whether lines wrap at the right edge.</summary>
    private bool Wraps;

    /// <summary>Whether the text scrolls to new lines, see <see cref="FollowedEnd"/>.</summary>
    private bool FollowsEnd;

    private TextZoom Zoom;

    /// <summary>Last pointer position, in pixels of the window.</summary>
    private Point Pointer;

    /// <summary>Value of <see cref="InputEvent.ScreenEdge"/> at the last move since the press, or empty before.</summary>
    private Point ScreenEdge;

    private CaretBlink Blink;

    /// <summary>Whether the blinking caret shows in this frame.</summary>
    private bool ShowsCaret;

    private DocumentRows Rows => Shown.Rows;

    private TextSelection Selection => Shown.Selection;

    private MatchingBrackets Brackets => Shown.Brackets;

    private ScrollbarPair Scrollbars => Shown.Scrollbars;

    public Scrollbar Vertical => Scrollbars.Vertical;

    private Scrollbar Horizontal => Scrollbars.Horizontal;

    /// <summary>Text from the view. Null after a build that left out the viewer.</summary>
    public TextDocument Document => Rows.Document;

    public TextRange SelectedRange => new(Selection.Start, Selection.End);

    /// <summary>Index of the line with the caret.</summary>
    public int CaretLine => Selection.Caret.Line;

    /// <summary>Row of the caret, or the closest visible row while the text still scrolls there.</summary>
    public override Rectangle PlaceToShow
    {
        get
        {
            var rowHeight = Layout.Cell.Height;
            var top = (Rows.GetRow(Selection.Caret) - Vertical.Offset) * rowHeight;
            var lowest = Math.Max(Place.Height - rowHeight, 0);
            return Place with { Y = Place.Y + (int)Math.Clamp(top, 0, lowest), Height = rowHeight };
        }
    }

    public override bool IsInteractive => true;

    public override PointerShape PointerShape
    {
        get
        {
            if (IsHeld && Scrollbars.IsPressed)
            {
                return PointerShape.Arrow;
            }

            var isDraggedFromText = Shown.IsSelecting && Shown.FirstLine == null;
            var isOnFold = Layout.View.Contains(Pointer) && (Layout.FindMark(Pointer) ?? Layout.FindFrame(Pointer)) != null;

            if (isOnFold && !isDraggedFromText)
            {
                return PointerShape.Hand;
            }

            return isDraggedFromText || Layout.TextArea.Contains(Pointer) ? PointerShape.Text : PointerShape.Arrow;
        }
    }

    public override bool DragsOutside => true;

    public override bool TakesWheel => Scrollbars.CanScroll;

    public override bool ZoomsByWheel => true;

    public override bool TakesButton(MouseButton button) => button is MouseButton.Left or MouseButton.Right;

    public override bool TakesFocusAt(Point position) => Layout.View.Contains(position);

    public override void BeforeBuild() => Rows.Document = null!;

    /// <summary>Sets the text and the font size. Another text shows from the start and without a selection, and keeps the zoom. Call in each build.</summary>
    /// <returns>Whether the text is another one than in the last build.</returns>
    public bool Update(Ui ui, TextDocument document, float fontSize, bool wraps, bool followsEnd)
    {
        var last = Shown;

        if (last == null || !last.Shows(document))
        {
            last?.Stop();
            Shown = new ShownDocument(document, Page!.Jobs);
            Layout.Rows = Rows;
        }

        Rows.Document = document;
        Wraps = wraps;
        FollowsEnd = followsEnd;
        Zoom.UsualSize = fontSize;
        Layout.FontSize = ui.Scale.ToFontPixels(Zoom.Size);
        Layout.Cell = ui.Fonts.GetCodeCell(Layout.FontSize);
        Pointer = ui.Pointer ?? Pointer;
        Shown.IsSelecting &= IsHeld;
        Total = document.LineCount;

        Scrollbars.Update(ui, IsHeld);

        TextPlace? caret = Selection.HasSelection ? null : Selection.Caret;
        Brackets.Update(document, caret, Page!.Jobs);
        return Shown != last;
    }

    /// <summary>Gets the selected part of a line as the text to find, or null.</summary>
    public string? GetTextToFind()
    {
        var (start, end) = SelectedRange;

        if (!Selection.HasSelection || start.Line != end.Line || end.Column - start.Column > LongestFoundText)
        {
            return null;
        }

        return Document.GetLine(start.Line).Text[start.Column..end.Column].ToString();
    }

    /// <summary>Selects a range with the caret at the start, and brings the range to the middle. Folded blocks around open.</summary>
    public void Show(Ui ui, TextRange range)
    {
        Rows.Reveal(range.Start.Line);
        Selection.Select(anchor: range.End, caret: range.Start);
        Shown.CentersSelection = true;
        Blink.Restart(ui);
    }

    /// <summary>Moves the caret to the start of a line.</summary>
    public void GoToLine(Ui ui, int line)
    {
        var place = new TextPlace(line, 0);
        Show(ui, new TextRange(place, place));
    }

    public override bool OnInput(Ui ui, in InputEvent input)
    {
        switch (input.Kind)
        {
            case InputKind.WheelTurned when !IsHeld || !Scrollbars.IsPressed:
                Turn(ui, input);
                return false;

            case InputKind.KeyPressed:
                return PressKey(ui, input);

            case InputKind.ButtonPressed:
                Pointer = input.Position;
                Press(ui, input);
                return true;

            case InputKind.PointerMoved when Shown.IsSelecting:
                Pointer = input.Position;
                ScreenEdge = input.ScreenEdge;
                DragSelection();
                return false;

            case InputKind.PointerMoved when Scrollbars.IsPressed:
                Scrollbars.Drag(input.Position);
                return false;

            case InputKind.FocusGained:
                Blink.Restart(ui);
                return false;

            default:
                return false;
        }
    }

    /// <summary>Scrolls by the wheel, or zooms with Ctrl.</summary>
    private void Turn(Ui ui, in InputEvent input)
    {
        if (input.Modifiers.HasFlag(KeyModifiers.Ctrl))
        {
            Zoom.Turn(input.Wheel.Y);
        }
        else
        {
            Scrollbars.Turn(ui, input);
        }
    }

    private void Press(Ui ui, in InputEvent input)
    {
        Shown.IsSelecting = false;
        Shown.HasDragScrolled = false;
        Shown.FirstLine = null;
        ScreenEdge = Point.Empty;

        if (Scrollbars.Press(ui, input) || input.Button != MouseButton.Left || !Layout.View.Contains(input.Position))
        {
            return;
        }

        Blink.Restart(ui);

        if (Layout.FindMark(input.Position) is { } fold)
        {
            SetFolded(fold, !Rows.IsFolded(fold));
            return;
        }

        var place = Layout.GetPlace(input.Position);
        var isShift = input.Modifiers.HasFlag(KeyModifiers.Shift);

        if (Layout.Numbers.Contains(input.Position))
        {
            Shown.FirstLine = place.Line;
            Shown.IsSelecting = true;
            Selection.SelectLines(place.Line, place.Line);
            Horizontal.ScrollTo(0);
        }
        else if (Layout.FindFrame(input.Position) is { } folded && !isShift)
        {
            Selection.SelectBlock(folded);

            if (input.IsDoubleClick)
            {
                SetFolded(folded, isFolded: false);
            }
        }
        else if (input.IsDoubleClick)
        {
            Selection.SelectWord(place);
        }
        else
        {
            Shown.IsSelecting = true;

            if (isShift)
            {
                Selection.ExtendTo(place);
            }
            else
            {
                Selection.MoveTo(place, extends: false);
                Selection.LeaveFolded();
            }
        }
    }

    private void SetFolded(TextFold fold, bool isFolded)
    {
        Rows.SetFolded(fold, isFolded);
        Shown.End.IsAttached = false;

        if (isFolded && !Selection.HasSelection)
        {
            // Also from outside of the block
            Selection.MoveBeside(fold);
        }
        else
        {
            Selection.LeaveFolded();
        }
    }

    /// <summary>Folds the innermost block around the caret that is not folded.</summary>
    private void FoldAtCaret()
    {
        if (FindOpenFold(Selection.Caret.Line) is { } fold)
        {
            SetFolded(fold, isFolded: true);
        }
    }

    /// <summary>Finds the innermost block around a line that is not folded, or null.</summary>
    private TextFold? FindOpenFold(int line)
    {
        if (Rows.GetFolded(line) is not { } folded)
        {
            return Document.GetFoldAround(line);
        }

        // With a selection, the caret stays in a folded block
        var start = folded.Start;

        while (start > 0 && Document.GetFoldAround(start - 1) is { } fold)
        {
            if (fold.Contains(line))
            {
                return fold;
            }

            // A block beside the folded one
            start = fold.Start;
        }

        return null;
    }

    /// <summary>Opens the folded block of the caret, or the one in the row above or below. The caret goes to the start of the block.</summary>
    private void OpenAtCaret()
    {
        var line = Selection.Caret.Line;
        var fold = Rows.GetFolded(line);

        if (fold == null && line > 0)
        {
            fold = Rows.GetFolded(line - 1);
        }

        if (fold == null && line + 1 < Document.LineCount)
        {
            fold = Rows.GetFolded(line + 1);
        }

        if (fold is not { } folded)
        {
            return;
        }

        SetFolded(folded, isFolded: false);

        if (!Selection.HasSelection)
        {
            Selection.MoveTo(new TextPlace(folded.Start, 0), extends: false);
        }
    }

    /// <summary>Extends the selection to the pointer, or to the closest visible place while the pointer is beside the text.</summary>
    private void DragSelection()
    {
        var area = Layout.TextArea;
        var x = Math.Max(Math.Min(Pointer.X, area.Right - 1), area.Left);
        var y = Math.Max(Math.Min(Pointer.Y, area.Bottom - 1), area.Top);
        var place = Layout.GetPlace(new Point(x, y));

        if (Shown.FirstLine is { } firstLine)
        {
            Selection.SelectLines(firstLine, place.Line);
        }
        else
        {
            Selection.ExtendTo(place);
        }
    }

    /// <summary>Scrolls while the pointer is held beside the text.</summary>
    private void ScrollToPointer(Ui ui)
    {
        var area = Layout.TextArea;
        var down = DragScroll.GetSpeed(Pointer.Y, area.Top, area.Bottom, ScreenEdge.Y, ui.Scale);
        var right = Shown.FirstLine == null ? DragScroll.GetSpeed(Pointer.X, area.Left, area.Right, ScreenEdge.X, ui.Scale) : 0;

        if (down != 0)
        {
            Vertical.ScrollOn(ui, down);
            Shown.HasDragScrolled = true;
        }

        if (right != 0)
        {
            Horizontal.ScrollOn(ui, right);
            Shown.HasDragScrolled = true;
        }
    }

    private bool PressKey(Ui ui, in InputEvent input)
    {
        if (input.Modifiers.HasFlag(KeyModifiers.Alt))
        {
            return false;
        }

        var isCtrl = input.Modifiers.HasFlag(KeyModifiers.Ctrl);
        var isShift = input.Modifiers.HasFlag(KeyModifiers.Shift);
        var visibleRows = Layout.TextArea.Height / Layout.Cell.Height;

        switch (input.Key)
        {
            case Key.Left:
                Selection.MoveLeft(byWord: isCtrl, extends: isShift);
                break;

            case Key.Right:
                Selection.MoveRight(byWord: isCtrl, extends: isShift);
                break;

            case Key.Up when !isCtrl:
                Selection.MoveUp(isShift);
                break;

            case Key.Down when !isCtrl:
                Selection.MoveDown(isShift);
                break;

            case Key.Up when !isShift:
                Vertical.MoveToStop(ui, Vertical.Offset - 1);
                return true;

            case Key.Down when !isShift:
                Vertical.MoveToStop(ui, Vertical.Offset + 1);
                return true;

            case Key.Up:
                FoldAtCaret();
                break;

            case Key.Down:
                OpenAtCaret();
                break;

            case Key.PageUp when !isCtrl:
                Selection.MoveByRows(-Math.Max(visibleRows - 1, 1), isShift);
                break;

            case Key.PageDown when !isCtrl:
                Selection.MoveByRows(Math.Max(visibleRows - 1, 1), isShift);
                break;

            case Key.Home when isCtrl:
                Rows.Reveal(0);
                Selection.MoveTo(default, isShift);
                break;

            case Key.Home:
                Selection.MoveToLineStart(isShift);
                break;

            case Key.End when isCtrl:
                Rows.Reveal(Document.End.Line);
                Selection.MoveTo(Document.End, isShift);
                break;

            case Key.End:
                Selection.MoveToLineEnd(isShift);
                break;

            case Key.A when isCtrl && !isShift:
                Selection.SelectAll();
                break;

            case Key.C or Key.Insert when isCtrl && !isShift:
                if (!input.IsRepeat)
                {
                    Copy(ui);
                }

                return true;

            // Some keyboards type the plus sign with Shift
            case Key.Plus when isCtrl:
                Zoom.Increase();
                return true;

            case Key.Minus when isCtrl && !isShift:
                Zoom.Decrease();
                return true;

            case Key.D0 when isCtrl && !isShift:
                Zoom.Reset();
                return true;

            default:
                return false;
        }

        Blink.Restart(ui);

        var isStep = input.Key is Key.Left or Key.Right or Key.Up or Key.Down;
        var staysInPlace = input.Key is Key.Left or Key.Right or Key.End or Key.A;
        Shown.CaretScroll = (StartsAtLeft: !staysInPlace, IsSmooth: !isStep);
        return true;
    }

    /// <summary>Copies the selection, or without one selects and copies the line of the caret.</summary>
    private void Copy(Ui ui)
    {
        if (!Selection.HasSelection)
        {
            Selection.SelectLines(Selection.Caret.Line, Selection.Caret.Line);
        }

        if (!Selection.HasSelection)
        {
            return;
        }

        var parts = Document.GetText(Selection.Start, Selection.End);
        var length = 0L;

        foreach (var part in parts)
        {
            length += part.Length;
        }

        if (length > CopiedAtOnce && Page!.Jobs is { } jobs)
        {
            ui.CopyLater(() => Join(parts), jobs);
        }
        else
        {
            ui.Copy(Join(parts));
        }
    }

    private static string Join(ReadOnlyMemory<char>[] parts) => string.Join(Environment.NewLine, parts);

    public override bool HasRows => Document != null;

    /// <summary>Describes a line, which can be folded into another one.</summary>
    public override RowEntry DescribeRow(int row)
    {
        var isSelected = Selection.HasSelection && row >= Selection.Start.Line && row <= Selection.End.Line;

        return new RowEntry(row, Document.GetLine(row).Text.ToString())
        {
            IsSelected = isSelected,
            IsExpanded = Document.GetFold(row) is { } fold ? !Rows.IsFolded(fold) : null,
        };
    }

    /// <summary>Folds or opens the block that begins in a line, or selects or shows a line.</summary>
    public override bool OnRowAction(Ui ui, ControlAction action, int row)
    {
        switch (action)
        {
            case ControlAction.Expand or ControlAction.Collapse when Document.GetFold(row) is { } fold:
                SetFolded(fold, isFolded: action == ControlAction.Collapse);
                return true;

            case ControlAction.Select:
                Show(ui, new TextRange(new TextPlace(row, 0), Document.GetLineEnd(row)));
                return true;

            case ControlAction.ScrollIntoView:
                GoToLine(ui, row);
                return true;

            default:
                return false;
        }
    }

    public override bool OnAction(Ui ui, ControlAction action, string? value)
    {
        if (action != ControlAction.Copy)
        {
            return false;
        }

        Copy(ui);
        return true;
    }

    /// <summary>Lays out the parts, scrolls, and updates the caret.</summary>
    public override void Animate(Ui ui)
    {
        var lastRange = Vertical.Range;
        Arrange(ui.Scale);

        if (Shown.CentersSelection)
        {
            CenterSelection(ui);
        }
        else if (Shown.CaretScroll is { } scroll)
        {
            ScrollToCaret(ui, scroll.StartsAtLeft, scroll.IsSmooth);
        }

        if (FollowsEnd)
        {
            Shown.End.Update(ui, lastRange, IsHeld);
        }

        Shown.CaretScroll = null;
        Shown.CentersSelection = false;

        if (Shown.IsSelecting)
        {
            ScrollToPointer(ui);
        }

        Shown.FirstRow.Update();
        Scrollbars.Show();
        Layout.ShownTop = (long)Math.Round(Vertical.ShownOffset * Layout.Cell.Height);
        Layout.ShownLeft = (long)Math.Round(Horizontal.ShownOffset * Layout.Cell.Width);

        if (Shown.IsSelecting && Shown.HasDragScrolled)
        {
            DragSelection();
        }

        ShowsCaret = IsFocused && ui.IsWindowActive && Blink.Update(ui);
    }

    /// <summary>Gets the width in pixels of the line numbers with the column for the fold boxes.</summary>
    public int GetNumbersWidth(Scale scale)
    {
        Span<char> digits = stackalloc char[10];
        Document.LineCount.TryFormat(digits, out var digitCount, provider: CultureInfo.InvariantCulture);

        // A free cell keeps the numbers away from the edge
        return (digitCount + 1) * Layout.Cell.Width + scale.ToPixels(Theme.FoldColumnWidth);
    }

    /// <summary>Divides <see cref="Control.Place"/> into line numbers, text and the scrollbars that the text needs.</summary>
    private void Arrange(Scale scale)
    {
        var cell = Layout.Cell;
        Layout.FoldColumnWidth = scale.ToPixels(Theme.FoldColumnWidth);
        Layout.TextSpace = scale.ToPixels(Theme.Spacing);

        var numbersWidth = GetNumbersWidth(scale);
        var freePlace = Place with { X = Place.X + numbersWidth, Width = Math.Max(Place.Width - numbersWidth, 0) };

        // The find button is above the vertical scrollbar
        var barWidth = scale.ToPixels(Theme.ScrollbarWidth);

        // The last column is for the caret and the line break
        var longestRow = Math.Max((freePlace.Width - barWidth - Layout.TextSpace) / cell.Width - 1, SmallestRow);
        var columns = Document.WidestLine + 1;
        int? wrappedColumns = null;

        if (Wraps)
        {
            columns = Math.Min(columns, longestRow + 1);
            wrappedColumns = longestRow;
        }

        Rows.Wrap(wrappedColumns, Page!.Jobs);

        if (Shown.CaretScroll != null || Shown.CentersSelection)
        {
            // Counts the wrapped rows of that part before the scrollbar gets its range
            Rows.GetRow(Selection.Caret);
        }

        Shown.FirstRow.Follow();

        var textWidth = Layout.TextSpace + columns * cell.Width;
        Layout.TextArea = Scrollbars.Arrange(freePlace, Rows.RowCount, textWidth, cell, scale, spaceAbove: barWidth);
        Layout.Numbers = new Rectangle(Place.X, Place.Y, numbersWidth, Layout.TextArea.Height);
    }

    /// <summary>Scrolls as little as possible to show the caret, with a row below and a column at both sides.</summary>
    /// <param name="ui">Builder of the window.</param>
    /// <param name="startsAtLeft">Whether to go back to the left edge first.</param>
    /// <param name="isSmooth">Whether to scroll in a motion.</param>
    private void ScrollToCaret(Ui ui, bool startsAtLeft, bool isSmooth)
    {
        var row = Rows.GetRow(Selection.Caret);
        var visibleRows = (double)Layout.TextArea.Height / Layout.Cell.Height;
        var top = Math.Min(Math.Max(Vertical.Offset, row + 2 - visibleRows), row);
        var lastLeft = startsAtLeft ? 0 : Horizontal.Offset;
        var left = GetLeftToShow(lastLeft, Selection.Caret);

        if (top != Vertical.Offset)
        {
            Vertical.MoveTo(ui, top, isSmooth);
        }

        if (left != Horizontal.Offset)
        {
            Horizontal.MoveTo(ui, left, isSmooth);
        }
    }

    /// <summary>Scrolls so that the row of the caret is in the middle, and the selection shows sideways.</summary>
    private void CenterSelection(Ui ui)
    {
        var visibleRows = (double)Layout.TextArea.Height / Layout.Cell.Height;
        var left = GetLeftToShow(Horizontal.Offset, Selection.End);

        Vertical.MoveToStop(ui, Rows.GetRow(Selection.Caret) - (visibleRows - 1) / 2);
        Horizontal.MoveTo(ui, GetLeftToShow(left, Selection.Start));
    }

    /// <summary>Gets the offset of <see cref="Horizontal"/> closest to another one that shows a place with a column at both sides.</summary>
    private double GetLeftToShow(double offset, TextPlace place)
    {
        var cell = Rows.GetCell(place);
        var visibleCells = (double)(Layout.TextArea.Width - Layout.TextSpace) / Layout.Cell.Width;
        return Math.Min(Math.Max(offset, cell + 2 - visibleCells), Math.Max(cell - 1, 0));
    }

    public override void Draw(Painter painter)
    {
        var theme = Theme.Current;
        var edge = painter.LineWidth;
        var numbers = Layout.Numbers;

        painter.Box(numbers with { Height = Place.Height }, theme.Border);
        painter.Box(new Rectangle(numbers.Right - edge, Place.Y, edge, Place.Height), theme.App);

        new TextRowPainter(painter, Layout, Selection, Brackets, ShowsCaret).Draw(Clip);

        painter.ReplaceClip(Clip);
        Scrollbars.Draw(painter, isHovered: Look.State == ControlState.Hovered);
    }
}
