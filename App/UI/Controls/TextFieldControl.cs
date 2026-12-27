using System.Drawing;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Field for a text on one line.</summary>
public static class TextFieldControl
{
    private sealed class State : Control
    {
        /// <summary>Width of the field in em, before growing into free space.</summary>
        private const int UsualWidth = 8;

        /// <summary>Time between two steps while the pointer is held beside the field.</summary>
        private static readonly TimeSpan ScrollInterval = TimeSpan.FromMilliseconds(50);

        private readonly TextEditor Editor = new();

        /// <summary>Incomplete text of an input method at the caret, or empty.</summary>
        private string Composition = string.Empty;

        /// <summary>Range of <see cref="Composition"/> that the input method converts, or an empty range at the caret.</summary>
        private Range ComposedRange;

        /// <summary>Text of the editor, with <see cref="Composition"/> at the caret.</summary>
        private string ShownText = string.Empty;

        /// <summary><see cref="ShownText"/> of the last painted build, or null before the first one.</summary>
        private ShapedText? Shaped;

        /// <summary>Pixels of the text that are scrolled out at the left.</summary>
        private int Scroll;

        /// <summary>Place of the caret in the last painted build, in pixels of the window.</summary>
        private Rectangle Caret;

        /// <summary>Whether the left button is held since a press on the field, so that the pointer selects text.</summary>
        private bool IsSelecting;

        /// <summary>Last pointer position while the field is held.</summary>
        private Point Pointer;

        /// <summary>Index of the character where the last double click was, and where a drag by words begins. Null after a single click.</summary>
        private int? FirstWord;

        /// <summary>Earliest time of the next step while the pointer is held beside the field.</summary>
        private TimeSpan NextScroll;

        /// <summary>Start time of the current blinking, with a visible caret.</summary>
        private TimeSpan BlinkStart;

        private bool IsCaretVisible;

        /// <summary>Font size in pixels per em.</summary>
        public int FontSize { get; set; }

        public ShapedText? Placeholder { get; set; }

        /// <summary>Whether Enter submits, or passes on to the parents of the field.</summary>
        public bool CanSubmit { get; set; }

        public string Text => Editor.Text;

        public override string? Value => Text;

        /// <summary>Name of the field, which is empty when the name of the row shows beside.</summary>
        protected override string HiddenText => Name;

        /// <summary>Whether the user changed the text. True only in the build with that input.</summary>
        public bool IsChanged { get; private set; }

        /// <summary>Whether the user pressed Enter. True only in the build with that input.</summary>
        public bool IsSubmitted { get; private set; }

        public override PointerShape PointerShape => PointerShape.Text;

        public override bool DragsOutside => true;

        public bool HasSelection => Editor.HasSelection;

        public bool IsAllSelected => Editor.SelectionStart == 0 && Editor.SelectionEnd == Text.Length;

        public override bool TakesButton(MouseButton button) => button is MouseButton.Left or MouseButton.Right;

        public override Rectangle? CaretPlace => Caret;

        /// <summary>Replaces the text after code has changed the value.</summary>
        public void SetText(Ui ui, string text)
        {
            if (Composition.Length > 0)
            {
                Composition = string.Empty;
                ui.EndComposition();
            }

            Editor.SetText(text);
            ShownText = text;
        }

        public override Measurement Measure(int width) => new(UsualWidth * FontSize, Placeholder!.Font.GetLineHeight(FontSize));

        public override void ClearResult()
        {
            base.ClearResult();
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
        public override void OnClick(in InputEvent input)
        {
            if (input.Button == MouseButton.Right)
            {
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
            BlinkStart = ui.Time;
            IsChanged |= Editor.Text != before;
            ShownText = Composition.Length > 0 ? Editor.Text.Insert(Editor.Caret, Composition) : Editor.Text;
        }

        /// <summary>Replaces the selection with a text, whose line breaks become spaces.</summary>
        private void Insert(string text) => Editor.Insert(text.ReplaceLineEndings(" "));

        private bool Handle(Ui ui, in InputEvent input)
        {
            switch (input.Kind)
            {
                case InputKind.KeyPressed:
                    // An input method gets all keys until the text is complete
                    return Composition.Length > 0 || PressKey(ui, input);

                case InputKind.TextTyped:
                    Composition = string.Empty;
                    Editor.Insert(input.Text!);
                    return true;

                case InputKind.TextComposed:
                    Compose(input);
                    return true;

                case InputKind.TextPasted:
                    if (Composition.Length == 0 && input.Text!.Length > 0)
                    {
                        Insert(input.Text);
                    }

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

                case InputKind.FocusLost:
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
                    // The text of the key comes as an input of its own
                    return !isCtrl && IsCharacter(input.Key);
            }
        }

        private static bool IsCharacter(Key key)
            => key is Key.Space or Key.Plus or Key.Minus or (>= Key.D0 and <= Key.D9) or (>= Key.A and <= Key.Z);

        private void Compose(in InputEvent input)
        {
            if (input.Text!.Length > 0)
            {
                Editor.DeleteSelection();
            }

            Composition = input.Text;
            ComposedRange = input.ComposedRange;
        }

        /// <summary>Makes the incomplete text of an input method a part of the text.</summary>
        /// <returns>Whether there was such a text.</returns>
        private bool CompleteComposition(Ui ui)
        {
            if (Composition.Length == 0)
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

        /// <summary>Scrolls while the pointer is held beside the field, lets the caret blink, and requests the frames for both.</summary>
        public void Animate(Ui ui)
        {
            if (IsHeld && IsSelecting && IsBeside(Pointer))
            {
                if (ui.Time >= NextScroll)
                {
                    NextScroll = ui.Time + ScrollInterval;
                    Drag(Pointer);
                }

                ui.WakeAt(NextScroll);
            }

            IsCaretVisible = true;

            if (IsFocused && ui.IsWindowActive && ui.InputSettings.CaretBlinkTime is { } blinkTime)
            {
                var changes = (int)((ui.Time - BlinkStart) / blinkTime);
                IsCaretVisible = changes % 2 == 0;
                ui.WakeAt(BlinkStart + (changes + 1) * blinkTime);
            }
        }

        public override void Draw(Painter painter)
        {
            var theme = Theme.Current;
            var color = Look.State == ControlState.Disabled ? theme.ContrastSoft : theme.Contrast;

            painter.Frame(Place, theme.AppSoft, Look);
            painter.ClipTo(ContentPlace);

            Shaped = painter.Shape(ShownText, Shaped);

            var composedCaret = Composition.Length > 0 ? ComposedRange.Start.Value : 0;
            var caretLeft = GetLeft(Editor.Caret + composedCaret);
            var caretWidth = painter.LineWidth;
            Scroll = GetScroll(caretLeft, ContentPlace.Width - caretWidth);

            var origin = ContentPlace.Location - new Size(Scroll, 0);
            Caret = new Rectangle(origin.X + caretLeft, ContentPlace.Y, caretWidth, ContentPlace.Height);

            if (Look.HasSelection)
            {
                painter.Box(GetPlace(origin, 0, ShownText.Length), theme.Accent);
            }
            else if (Look.HasFocusRing && Editor.HasSelection)
            {
                painter.Box(GetPlace(origin, Editor.SelectionStart, Editor.SelectionEnd), theme.Accent);
            }

            if (ShownText.Length == 0)
            {
                painter.UncutText(origin, Placeholder!, FontSize, theme.Placeholder);
            }

            painter.UncutText(origin, Shaped, FontSize, color);

            if (Composition.Length > 0)
            {
                DrawComposition(painter, origin, color);
            }

            if (Look.HasFocusRing && IsCaretVisible)
            {
                painter.Box(Caret, color);
            }
        }

        /// <summary>Underlines the incomplete text, with a thicker line below the part that the input method converts.</summary>
        private void DrawComposition(Painter painter, Point origin, Color color)
        {
            var start = Editor.Caret;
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

    /// <summary>Shows a field for a text, which takes a share of the free width.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for automation. Empty in a row or column that has a name.</param>
    /// <param name="text">Text of the field, replaced after each change by the user.</param>
    /// <param name="placeholder">Text that shows while the field is empty.</param>
    /// <param name="size">Font size.</param>
    /// <returns>Whether the user changed the text.</returns>
    public static bool TextField(this Ui ui, string name, ref string text, string placeholder = "", TextSize size = TextSize.Normal, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var field = Add(ui, name, ref text, placeholder, size, file, line);
        field.CanSubmit = false;
        return field.IsChanged;
    }

    /// <summary>Shows a field for a text that Enter submits.</summary>
    /// <param name="isSubmitted">Whether the user pressed Enter, which leaves the text as it is.</param>
    /// <inheritdoc cref="TextField(Ui, string, ref string, string, TextSize, string, int)"/>
    public static bool TextField(this Ui ui, string name, ref string text, out bool isSubmitted, string placeholder = "", TextSize size = TextSize.Normal, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var field = Add(ui, name, ref text, placeholder, size, file, line);
        field.CanSubmit = true;
        isSubmitted = field.IsSubmitted;
        return field.IsChanged;
    }

    private static State Add(Ui ui, string name, ref string text, string placeholder, TextSize size, string file, int line)
    {
        var field = ui.Add<State>(Role.TextField, name, file, line, new LayoutStyle { Width = Sizing.Grow, Padding = Theme.FramePadding });

        field.FontSize = ui.Scale.ToFontPixels(Theme.GetFontSize(size));
        field.Placeholder = ui.Fonts.Shape(placeholder);

        if (ui.GetMenu(field) != null)
        {
            BuildMenu(ui, field);
        }

        if (field.IsChanged)
        {
            text = field.Text;
        }
        else if (field.Text != text)
        {
            field.SetText(ui, text);
        }

        field.Animate(ui);
        return field;
    }

    /// <summary>Builds the context menu, whose items change the field.</summary>
    private static void BuildMenu(Ui ui, State field)
    {
        using (ui.ContextMenu())
        {
            using (ui.Disable(!field.HasSelection))
            {
                if (ui.MenuItem("Cut", accessKey: 'T'))
                {
                    field.Copy(ui);
                    field.Delete(ui);
                }

                if (ui.MenuItem("Copy", accessKey: 'C'))
                {
                    field.Copy(ui);
                }
            }

            using (ui.Disable(!ui.CanPaste))
            {
                if (ui.MenuItem("Paste", accessKey: 'P'))
                {
                    ui.Paste(field);
                }
            }

            using (ui.Disable(!field.HasSelection))
            {
                if (ui.MenuItem("Delete", accessKey: 'D'))
                {
                    field.Delete(ui);
                }
            }

            using (ui.Disable(field.IsAllSelected))
            {
                if (ui.MenuItem("Select all", accessKey: 'A'))
                {
                    field.SelectAll();
                }
            }
        }
    }
}
