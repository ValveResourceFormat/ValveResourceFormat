using System.Drawing;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Frame with a text on one line that the user can edit.</summary>
internal class TextField : Control
{
    /// <summary>Time between two steps while the pointer is held beside the field.</summary>
    private static readonly TimeSpan ScrollInterval = TimeSpan.FromMilliseconds(50);

    private readonly TextEditor Editor = new();

    /// <summary>Incomplete text of an input method that shows in place of the selection, or empty.</summary>
    private string Composition = string.Empty;

    /// <summary>Range of <see cref="Composition"/> that the input method converts, or an empty range at the caret.</summary>
    private Range ComposedRange;

    /// <summary>Text of the editor, or with <see cref="Composition"/> in place of the selection.</summary>
    private string ShownText = string.Empty;

    /// <summary>Index of the caret in <see cref="ShownText"/>.</summary>
    private int ShownCaret => IsComposing ? Editor.SelectionStart + ComposedRange.Start.Value : Editor.Caret;

    /// <summary><see cref="ShownText"/> of the last <see cref="Animate"/>, or null before the first one.</summary>
    private ShapedText? Shaped;

    /// <summary>Pixels of the text that are scrolled out at the left.</summary>
    private int Scroll;

    /// <summary>Place of the caret in the last painted build, in pixels of the window.</summary>
    private Rectangle Caret;

    /// <summary>Whether the last press selects text, as long as the field is held.</summary>
    protected bool IsSelecting { get; set; }

    /// <summary>Last pointer position while the field is held.</summary>
    private Point Pointer;

    /// <summary>Index of the character where the last double click was, and where a drag by words begins. Null after a single click.</summary>
    private int? FirstWord;

    /// <summary>Earliest time of the next step while the pointer is held beside the field.</summary>
    private TimeSpan NextScroll;

    private CaretBlink Blink;

    /// <summary>Whether the blinking caret shows in this frame.</summary>
    private bool ShowsCaret;

    /// <summary>Font size in pixels per em.</summary>
    public int FontSize { get; set; }

    /// <summary>Width in em, before growing into free space.</summary>
    public int UsualWidth { get; set; } = Theme.FieldWidth;

    public ShapedText? Placeholder { get; set; }

    /// <summary>Whether Enter submits, or passes on to the parents of the field.</summary>
    public bool CanSubmit { get; set; }

    /// <summary>Whether the field is inside of a <see cref="FieldFrameControl.FieldFrame"/>, which draws the frame.</summary>
    private bool IsInFrame => Parent is FieldFrameControl.State;

    /// <summary>Whether a held Enter submits again and again, also together with Alt.</summary>
    public bool RepeatsSubmit { get; set; }

    public string Text => Editor.Text;

    /// <inheritdoc cref="TextEditor.MaxLength"/>
    public int MaxLength { set => Editor.MaxLength = value; }

    /// <summary>Whether an input method shows incomplete text, and gets all keys.</summary>
    protected bool IsComposing => Composition.Length > 0;

    /// <summary>Width of the whole shown text in pixels. Known once the field was painted.</summary>
    protected int TextWidth => GetLeft(ShownText.Length);

    public override string? Value => Text;

    /// <summary>Whether <see cref="ShownText"/> was wider than the field in the last painted build.</summary>
    private bool IsTextTooWide;

    /// <summary>Text or placeholder that doesn't fit, or else the name. The name is empty when that of the row shows beside.</summary>
    protected override ReadOnlySpan<char> HiddenText
    {
        get
        {
            if (IsTextTooWide)
            {
                return ShownText;
            }

            return IsCut ? Placeholder!.Text : Name;
        }
    }

    /// <summary>Whether the user changed the text. True only in the build with that input.</summary>
    public bool IsChanged { get; private set; }

    /// <summary>Whether the user pressed Enter. True only in the build with that input.</summary>
    public bool IsSubmitted { get; private set; }

    public override bool IsInteractive => true;

    public override PointerShape PointerShape => PointerShape.Text;

    public override bool DragsOutside => true;

    public bool HasSelection => Editor.HasSelection;

    public bool IsAllSelected => Editor.SelectionStart == 0 && Editor.SelectionEnd == Text.Length;

    public override bool TakesButton(MouseButton button) => button is MouseButton.Left or MouseButton.Right;

    public override bool ShowsRingAfterPress => true;

    public override Rectangle? CaretPlace => Caret;

    /// <summary>Whether a key types a character. An input method gets all keys until the text is complete.</summary>
    public override bool TakesText(in InputEvent key) => IsComposing || base.TakesText(key);

    /// <summary>Replaces the text after code has changed the value.</summary>
    public void SetText(Ui ui, string text)
    {
        if (IsComposing)
        {
            Composition = string.Empty;
            ui.EndComposition();
        }

        Editor.SetText(text);
        ShownText = text;
    }

    /// <summary>Measures one line, which can shrink to the width of one character, because the text scrolls.</summary>
    public override Measurement Measure(int width)
    {
        var shownWidth = Math.Clamp(width, FontSize, UsualWidth * FontSize);
        var measured = new Measurement(shownWidth, Placeholder!.Font.GetLineHeight(FontSize), smallestWidth: FontSize);

        // The buttons beside go before the text gets narrower
        return IsInFrame ? measured with { UnbrokenWidth = FieldFrameControl.SmallestTextWidth * FontSize } : measured;
    }

    public override void ClearResult()
    {
        IsChanged = false;
        IsSubmitted = false;
    }

    public override bool OnInput(Ui ui, in InputEvent input)
    {
        var before = Editor.Text;

        if (!Handle(ui, input))
        {
            return false;
        }

        FinishChange(ui, before);
        return true;
    }

    public override bool OnAction(Ui ui, ControlAction action, string? value)
    {
        var before = Editor.Text;

        switch (action)
        {
            case ControlAction.Set when value != null:
                CompleteComposition(ui);
                Editor.SelectAll();
                Insert(value);
                break;

            case ControlAction.Submit when CanSubmit:
                IsSubmitted = true;
                break;

            default:
                return false;
        }

        FinishChange(ui, before);
        return true;
    }

    /// <summary>Opens the context menu at the pointer after a click with the right button.</summary>
    public override void OnClick(Ui ui, in InputEvent input)
    {
        if (input.Button == MouseButton.Right)
        {
            var before = Editor.Text;

            if (CompleteComposition(ui))
            {
                FinishChange(ui, before);
            }

            Page!.OpenMenu(this, new Rectangle(input.Position, Size.Empty), isByKey: false);
        }
    }

    public void Copy(Ui ui)
    {
        if (Editor.HasSelection)
        {
            ui.Copy(Editor.SelectedText);
        }
    }

    public void Delete(Ui ui)
    {
        var before = Editor.Text;
        Editor.DeleteSelection();
        FinishChange(ui, before);
    }

    public void SelectAll() => Editor.SelectAll();

    /// <summary>Updates what depends on the text and the caret, after an input, an action or an item of the menu.</summary>
    /// <param name="ui">Builder of the window.</param>
    /// <param name="before">Text before the change.</param>
    private void FinishChange(Ui ui, string before)
    {
        Blink.Restart(ui);
        IsChanged |= Editor.Text != before;
        ShownText = Editor.Text;

        if (IsComposing)
        {
            var length = Editor.SelectionEnd - Editor.SelectionStart;
            ShownText = Editor.Text.Remove(Editor.SelectionStart, length).Insert(Editor.SelectionStart, Composition);
        }
    }

    /// <summary>Replaces the selection with a text, whose line breaks become spaces.</summary>
    private void Insert(string text) => Editor.Insert(text.ReplaceLineEndings(" "));

    private bool Handle(Ui ui, in InputEvent input)
    {
        switch (input.Kind)
        {
            case InputKind.KeyPressed:
                return !IsComposing && PressKey(ui, input);

            case InputKind.TextTyped:
                Composition = string.Empty;
                Editor.Insert(input.Text!);
                return true;

            case InputKind.TextComposed:
                Compose(input);
                return true;

            case InputKind.ButtonPressed:
                CompleteComposition(ui);
                IsSelecting = input.Button == MouseButton.Left;

                if (IsSelecting)
                {
                    Press(input);
                }
                else
                {
                    PressRight(input.Position);
                }

                return true;

            case InputKind.PointerMoved when IsSelecting:
                Drag(input.Position);
                return true;

            case InputKind.FocusGained:
                Editor.SelectAll();
                return true;

            case InputKind.FocusLost or InputKind.ChangeRequested:
                return CompleteComposition(ui);

            default:
                return false;
        }
    }

    /// <summary>Handles a key while no text is composed.</summary>
    private bool PressKey(Ui ui, in InputEvent input)
    {
        if (input.IsMenuKey)
        {
            if (!input.IsRepeat)
            {
                Page!.OpenMenu(this, Caret, isByKey: true);
            }

            return true;
        }

        if (RepeatsSubmit && input.Key == Key.Enter)
        {
            IsSubmitted = true;
            return true;
        }

        // Ctrl and Alt together type characters on some keyboards
        if (input.Modifiers.HasFlag(KeyModifiers.Alt))
        {
            return false;
        }

        var isCtrl = input.Modifiers.HasFlag(KeyModifiers.Ctrl);
        var isShift = input.Modifiers.HasFlag(KeyModifiers.Shift);

        switch (input.Key)
        {
            case Key.Left:
                Editor.MoveLeft(byWord: isCtrl, extends: isShift);
                return true;

            case Key.Right:
                Editor.MoveRight(byWord: isCtrl, extends: isShift);
                return true;

            case Key.Home:
                Editor.MoveTo(0, extends: isShift);
                return true;

            case Key.End:
                Editor.MoveTo(Editor.Text.Length, extends: isShift);
                return true;

            case Key.Backspace:
                Editor.DeleteLeft(byWord: isCtrl);
                return true;

            case Key.Delete when isShift:
            case Key.X when isCtrl:
                Copy(ui);
                Editor.DeleteSelection();
                return true;

            case Key.Delete:
                Editor.DeleteRight(byWord: isCtrl);
                return true;

            case Key.Insert when isCtrl:
            case Key.C when isCtrl:
                if (!input.IsRepeat)
                {
                    Copy(ui);
                }

                return true;

            case Key.Insert or Key.V when input.Text != null:
                if (input.Text.Length > 0)
                {
                    Insert(input.Text);
                }

                return true;

            case Key.A when isCtrl:
                Editor.SelectAll();
                return true;

            case Key.Z when isCtrl:
                if (!input.IsRepeat)
                {
                    Editor.Undo();
                }

                return true;

            case Key.Enter when CanSubmit:
                IsSubmitted = !input.IsRepeat;
                return true;

            default:
                return false;
        }
    }

    private void Compose(in InputEvent input)
    {
        Composition = input.Text!;
        ComposedRange = input.ComposedRange;

        // End the drag, because the complete text replaces this selection
        IsSelecting = false;
    }

    /// <summary>Makes the incomplete text of an input method a part of the text.</summary>
    /// <returns>Whether there was such a text.</returns>
    protected bool CompleteComposition(Ui ui)
    {
        if (!IsComposing)
        {
            return false;
        }

        Editor.Insert(Composition);
        Composition = string.Empty;
        ui.EndComposition();
        return true;
    }

    private void Press(in InputEvent input)
    {
        var index = GetIndex(input.Position, byWord: input.IsDoubleClick);
        Pointer = input.Position;
        FirstWord = input.IsDoubleClick ? index : null;

        if (input.IsDoubleClick)
        {
            Editor.SelectWords(index, index);
        }
        else
        {
            Editor.MoveTo(index, extends: input.Modifiers.HasFlag(KeyModifiers.Shift));
        }
    }

    /// <summary>Moves the caret to the pointer, unless the pointer is on the selection.</summary>
    private void PressRight(Point position)
    {
        var character = GetIndex(position, byWord: true);

        if (character < Editor.SelectionStart || character >= Editor.SelectionEnd)
        {
            Editor.MoveTo(GetIndex(position, byWord: false), extends: false);
        }
    }

    /// <summary>Extends the selection to the pointer. Beside the field, moves by at least one character, which scrolls the text.</summary>
    private void Drag(Point position)
    {
        Pointer = position;
        var index = GetIndex(position, byWord: FirstWord != null);

        if (position.X < Place.Left)
        {
            index = Math.Min(index, TextBoundaries.GetPreviousCharacter(Editor.Text, Editor.Caret));
        }
        else if (position.X >= Place.Right)
        {
            index = Math.Max(index, TextBoundaries.GetNextCharacter(Editor.Text, Editor.Caret));
        }

        if (FirstWord is { } firstWord)
        {
            Editor.SelectWords(firstWord, index);
        }
        else
        {
            Editor.MoveTo(index, extends: true);
        }
    }

    /// <summary>Finds a character of the last painted text at a position in the window.</summary>
    /// <param name="position">Position in pixels of the window.</param>
    /// <param name="byWord">Whether to find the character under the position, or the one that starts closest.</param>
    private int GetIndex(Point position, bool byWord)
    {
        var x = position.X;

        if (!IsBeside(position))
        {
            // In the padding, the closest pixel of the text counts. The last pixels are left for the caret.
            x = Math.Max(Math.Min(x, ContentPlace.Right - Caret.Width - 1), ContentPlace.Left);
        }

        var middleOfPixel = (x + 0.5f - ContentPlace.X + Scroll) / FontSize;
        var index = byWord ? Shaped!.GetIndexAt(middleOfPixel) : Shaped!.GetClosestIndex(middleOfPixel);

        // An input of the same frame may have changed the text
        return TextBoundaries.GetPreviousCharacter(Editor.Text, index + 1);
    }

    /// <summary>Whether a position is to the left or right of the field.</summary>
    private bool IsBeside(Point position) => position.X < Place.Left || position.X >= Place.Right;

    /// <summary>Scrolls while the pointer is held beside the field, and requests the frame for the next step.</summary>
    public void ScrollToPointer(Ui ui)
    {
        if (!IsHeld || !IsSelecting || !IsBeside(Pointer))
        {
            return;
        }

        if (ui.Time >= NextScroll)
        {
            NextScroll = ui.Time + ScrollInterval;
            Drag(Pointer);
        }

        ui.WakeAt(NextScroll);
    }

    /// <summary>
    /// Shapes the text, and scrolls to the caret.
    /// Lets the caret of the focused field blink, and requests the frame for the next change.
    /// </summary>
    public override void Animate(Ui ui)
    {
        Shaped = ui.Fonts.ShapeChanging(ShownText, Shaped);
        IsTextTooWide = TextWidth > ContentPlace.Width;

        var caretLeft = GetLeft(ShownCaret);
        var caretWidth = Scale.ToPixels(1);
        Scroll = GetScroll(caretLeft, ContentPlace.Width - caretWidth);
        Caret = new Rectangle(ContentPlace.X - Scroll + caretLeft, ContentPlace.Y, caretWidth, ContentPlace.Height);

        // A fixed look doesn't blink
        var blinks = IsFocused && ui.IsWindowActive;
        ShowsCaret = Look.HasFocusRing && (!blinks || Blink.Update(ui));
    }

    public override void Draw(Painter painter)
    {
        var theme = Theme.Current;
        var color = Look.State == ControlState.Disabled ? theme.ContrastSoft : theme.Contrast;

        // The picture of a closing group shows a field that Animate has left out
        Shaped = painter.Shape(ShownText, Shaped);

        if (!IsInFrame)
        {
            painter.Frame(Place, theme.AppSoft, Look);
        }

        painter.ClipTo(ContentPlace);

        var origin = ContentPlace.Location - new Size(Scroll, 0);

        if (Look.HasSelection)
        {
            painter.Box(GetPlace(origin, 0, ShownText.Length), theme.Accent);
        }
        else if (Look.HasFocusRing && Editor.HasSelection && !IsComposing)
        {
            painter.Box(GetPlace(origin, Editor.SelectionStart, Editor.SelectionEnd), theme.Accent);
        }

        if (ShownText.Length == 0)
        {
            painter.Text(ContentPlace, Placeholder!, FontSize, theme.Placeholder);
        }

        painter.UncutText(origin, Shaped, FontSize, color);

        if (IsComposing)
        {
            DrawComposition(painter, origin, color);
        }

        if (ShowsCaret)
        {
            painter.Box(GetPlace(origin, ShownCaret, ShownCaret) with { Width = Caret.Width }, color);
        }
    }

    /// <summary>Underlines the incomplete text, with a thicker line below the part that the input method converts.</summary>
    private void DrawComposition(Painter painter, Point origin, Color color)
    {
        var start = Editor.SelectionStart;
        var (offset, length) = ComposedRange.GetOffsetAndLength(Composition.Length);

        var line = GetPlace(origin, start, start + Composition.Length);
        line.Y = line.Bottom - painter.LineWidth;
        line.Height = painter.LineWidth;
        painter.Box(line, color);

        var converted = GetPlace(origin, start + offset, start + offset + length);
        converted.Y = converted.Bottom - 2 * painter.LineWidth;
        converted.Height = 2 * painter.LineWidth;
        painter.Box(converted, color);
    }

    /// <summary>Gets the distance in pixels from the start of the shown text to a character.</summary>
    private int GetLeft(int index) => (int)MathF.Round(Shaped!.GetPosition(index) * FontSize);

    /// <summary>Gets the place of a range of the shown text in the window.</summary>
    private Rectangle GetPlace(Point origin, int start, int end)
        => Rectangle.FromLTRB(origin.X + GetLeft(start), ContentPlace.Top, origin.X + GetLeft(end), ContentPlace.Bottom);

    /// <summary>Scrolls as little as possible to show the caret. Without the focus, the field shows the start of the text.</summary>
    /// <param name="caretLeft">Distance in pixels from the start of the text to the caret.</param>
    /// <param name="width">Visible width in pixels, without the caret.</param>
    private int GetScroll(int caretLeft, int width)
    {
        if (!IsFocused)
        {
            return 0;
        }

        // Leave no free space at the right while text is scrolled out at the left
        var largest = Math.Max(GetLeft(ShownText.Length) - width, 0);
        var scroll = Math.Min(Scroll, largest);

        return Math.Max(Math.Min(scroll, caretLeft), caretLeft - width);
    }
}
