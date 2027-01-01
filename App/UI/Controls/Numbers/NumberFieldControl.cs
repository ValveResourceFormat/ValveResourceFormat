using System.Globalization;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Field for a number, which also changes by keys, by the wheel and by a drag with the middle button.</summary>
public static class NumberFieldControl
{
    /// <summary>Step of a drag without limits, so that a drag ends at a round number.</summary>
    private const double FreeDragStep = 0.1;

    internal sealed class State : TextField
    {
        /// <summary>Distance of a drag through the whole range, in pixels at 100% scale.</summary>
        private const int DragDistance = 300;

        /// <summary>Distance of a drag that adds 1 to a number without limits, in pixels at 100% scale.</summary>
        private const int UnitDistance = 30;

        /// <summary>Value that <see cref="NumberText"/> shows, or null before the first build.</summary>
        private double? ShownValue;

        /// <summary>Text of <see cref="ShownValue"/>. <see cref="TextField.Text"/> differs only while the user types.</summary>
        private string NumberText = string.Empty;

        /// <summary>X of the press that began the drag, in pixels of the window.</summary>
        private int PressedX;

        /// <summary>Parts of a notch that the wheel turned since the last step.</summary>
        private float TurnedNotches;

        public EditedNumber Number { get; } = new();

        /// <summary>Number of decimal places that the field shows, 0 for whole numbers.</summary>
        public int Decimals { get; set; }

        /// <summary>Whether a text with decimal places is no number. Otherwise, the number goes to the closest step.</summary>
        public bool TakesOnlyIntegers { get; set; }

        public override NumberInRange? NumberInRange => new NumberInRange(Number.Value, Number.Smallest, Number.Largest, IsWhole: Decimals == 0);

        /// <summary>Measures a field that can shrink to the frame, for several of them in a narrow row.</summary>
        public override Measurement Measure(int width) => base.Measure(width) with { SmallestWidth = 0, UnbrokenWidth = 0 };

        public override bool TakesButton(MouseButton button) => true;

        public override bool TakesWheel => IsFocused;

        public override void ClearResult()
        {
            base.ClearResult();
            Number.ClearResult();
            PassesKeyOn = false;
        }

        /// <summary>
        /// Shows the current value, unless the user has typed another text. Drops a text that was pasted after the field has lost the focus.
        /// Call in each build, after the update of <see cref="Number"/>.
        /// </summary>
        public void Show(Ui ui)
        {
            var isTyping = IsFocused && (IsComposing || Text != NumberText);

            if (ShownValue is not { } shown || !shown.Equals(Number.Value))
            {
                ShownValue = Number.Value;

                // Adding 0 turns a rounded "-0" into "0"
                var rounded = Math.Round(Number.Value, Decimals) + 0.0;
                NumberText = rounded.ToString(CultureInfo.InvariantCulture);
            }

            if (!isTyping && Text != NumberText)
            {
                SetText(ui, NumberText);
            }

            ScrollToPointer(ui);
        }

        public override bool OnInput(Ui ui, in InputEvent input)
        {
            switch (input.Kind)
            {
                case InputKind.KeyPressed when Number.IsDragged && input.Key == Key.Escape:
                    Number.CancelDrag();
                    return true;

                case InputKind.KeyPressed when !IsComposing && input.Modifiers == KeyModifiers.None && input.Key is Key.Up or Key.Down or Key.Enter:
                    return PressNumberKey(ui, input.Key);

                case InputKind.WheelTurned when input.Wheel.Y != 0 && input.Modifiers == KeyModifiers.None:
                    Turn(ui, input.Wheel.Y);
                    return Number.IsChanged;

                case InputKind.ButtonPressed when input.Button == MouseButton.Middle:
                    TakeTypedNumber(ui);
                    IsSelecting = false;
                    PressedX = input.Position.X;
                    Number.BeginDrag();
                    return true;

                case InputKind.PointerMoved when Number.IsDragged:
                    Drag(ui, input.Position.X);
                    return Number.IsChanged;

                case InputKind.ButtonReleased when Number.IsDragged:
                    Number.EndDrag();
                    return true;

                case InputKind.FocusLost:
                    var wasDragged = Number.IsDragged;
                    TurnedNotches = 0;
                    Number.EndDrag();
                    TakeTypedNumber(ui);
                    return wasDragged || Number.IsChanged;

                case InputKind.ChangeRequested:
                    TakeTypedNumber(ui);
                    return Number.IsChanged;

                default:
                    return base.OnInput(ui, input);
            }
        }

        /// <summary>Handles Up, Down and Enter.</summary>
        /// <returns>False for Enter without a new text, which goes on to the controls around.</returns>
        private bool PressNumberKey(Ui ui, Key key)
        {
            var isNumber = TakeTypedNumber(ui);

            switch (key)
            {
                case Key.Up:
                    Number.Move(1);
                    return true;

                case Key.Down:
                    Number.Move(-1);
                    return true;

                default:
                    // A dialog closes with the new number, which the view has to get first
                    PassesKeyOn = Number.IsChanged;
                    return PassesKeyOn || !isNumber;
            }
        }

        /// <summary>Changes the number by a step for each notch. The small steps of a touchpad add up.</summary>
        private void Turn(Ui ui, float notches)
        {
            TurnedNotches += notches;
            var steps = (int)TurnedNotches;
            TurnedNotches -= steps;

            if (steps != 0)
            {
                TakeTypedNumber(ui);
                Number.Move(steps);
            }
        }

        private void Drag(Ui ui, int x)
        {
            var distance = (double)(x - PressedX);

            if (Number.HasLimits)
            {
                Number.DragBy(distance / ui.Scale.ToPixels(DragDistance) * (Number.Largest - Number.Smallest));
            }
            else
            {
                Number.DragBy(distance / ui.Scale.ToPixels(UnitDistance));
            }
        }

        /// <summary>Changes the value to the typed number, or drops a text that is no number.</summary>
        /// <returns>False for such a text.</returns>
        private bool TakeTypedNumber(Ui ui)
        {
            CompleteComposition(ui);

            // Keep the decimal places that the field doesn't show
            if (Text == NumberText)
            {
                return true;
            }

            var isNumber = EditedNumber.TryParse(Text, TakesOnlyIntegers, out var typed);

            if (isNumber)
            {
                Number.Choose(typed);
            }

            SetText(ui, NumberText);
            return isNumber;
        }

        /// <summary>Changes the value to the number typed so far, and leaves the text as it is. Any other text, or one pasted without the focus, changes nothing.</summary>
        public void FollowTyping()
        {
            if (IsFocused && IsChanged && EditedNumber.TryParse(Text, TakesOnlyIntegers, out var typed))
            {
                Number.Choose(typed);
            }
        }

        public override bool OnAction(Ui ui, ControlAction action, string? value)
        {
            switch (action)
            {
                case ControlAction.Set when EditedNumber.TryParse(value, TakesOnlyIntegers, out var number):
                    SetText(ui, NumberText);
                    Number.Choose(number);
                    return true;

                case ControlAction.Increment:
                    return PressNumberKey(ui, Key.Up);

                case ControlAction.Decrement:
                    return PressNumberKey(ui, Key.Down);

                default:
                    return false;
            }
        }

        public override void Draw(Painter painter)
        {
            base.Draw(painter);

            // LayoutChecker reports a field that is too narrow for the number
            IsCut = TextWidth > ContentPlace.Width;
        }
    }

    /// <summary>Shows a field for a whole number, which takes a share of the free width.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for automation. Empty in a row or column that has a name.</param>
    /// <param name="value">Number of the field, replaced after each change by the user. A number outside of the limits shows unchanged.</param>
    /// <param name="min">Lowest number that the user can set.</param>
    /// <param name="max">Highest number that the user can set.</param>
    /// <param name="step">Distance between two numbers that the user can set, counted from 0. A key changes the number by a step.</param>
    /// <param name="followsTyping">Whether each typed character counts at once.</param>
    /// <param name="maxLength">Number of characters that the user can type.</param>
    /// <returns>Whether the user changed the number. Without <paramref name="followsTyping"/>, a typed number counts after Enter or when the field loses the focus.</returns>
    public static bool NumberField(this Ui ui, string name, ref int value, int min, int max, int step = 1, bool followsTyping = false, int maxLength = TextEditor.DefaultMaxLength, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var field = Add(ui, name, min, max, step, decimals: 0, followsTyping, file, line);
        field.MaxLength = maxLength;
        var isChanged = field.Number.Update(ref value, field.IsHeld);
        field.Show(ui);
        return isChanged;
    }

    /// <summary>
    /// Shows a field for a number, which takes a share of the free width.
    /// Keys and drags go in steps of 1, 0.1 or 0.01, whichever fits the range.
    /// </summary>
    /// <param name="decimals">Largest number of decimal places that the field shows.</param>
    /// <inheritdoc cref="NumberField(Ui, string, ref int, int, int, int, bool, string, int)"/>
    public static bool NumberField(this Ui ui, string name, ref float value, double min, double max, int decimals = 4, bool followsTyping = false, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var field = Add(ui, name, min, max, step: null, decimals, followsTyping, file, line);
        var isChanged = field.Number.Update(ref value, field.IsHeld);
        field.Show(ui);
        return isChanged;
    }

    /// <inheritdoc cref="NumberField(Ui, string, ref int, int, int, int, bool, string, int)"/>
    public static void NumberField(this Ui ui, string name, IValue<int> value, int min, int max, int step = 1, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var field = Add(ui, name, min, max, step, decimals: 0, followsTyping: false, file, line);
        field.Number.Update(value, field.IsHeld);
        field.Show(ui);
    }

    /// <inheritdoc cref="NumberField(Ui, string, ref float, double, double, int, bool, string, int)"/>
    public static void NumberField(this Ui ui, string name, IValue<float> value, double min, double max, int decimals = 4, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var field = Add(ui, name, min, max, step: null, decimals, followsTyping: false, file, line);
        field.Number.Update(value, field.IsHeld);
        field.Show(ui);
    }

    /// <summary>
    /// Shows a field that takes any number, over a share of the free width.
    /// Keys go in steps of 1, and drags in steps of 0.1.
    /// </summary>
    /// <param name="decimals">Largest number of decimal places that the field shows.</param>
    /// <inheritdoc cref="NumberField(Ui, string, ref int, int, int, int, bool, string, int)"/>
    public static bool NumberField(this Ui ui, string name, ref float value, int decimals = 3, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var field = AddWithoutLimits(ui, name, decimals, file, line);
        var isChanged = field.Number.Update(ref value, field.IsHeld);
        field.Show(ui);
        return isChanged;
    }

    /// <inheritdoc cref="NumberField(Ui, string, ref float, int, string, int)"/>
    public static void NumberField(this Ui ui, string name, IValue<float> value, int decimals = 3, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var field = AddWithoutLimits(ui, name, decimals, file, line);
        field.Number.Update(value, field.IsHeld);
        field.Show(ui);
    }

    /// <summary>Adds a field that takes any number. The caller updates it with the value of the view, and calls <see cref="State.Show"/>.</summary>
    internal static State AddWithoutLimits(Ui ui, string name, int decimals, string file, int line, int spaceBesideText = Theme.Spacing)
    {
        var field = Add(ui, name, decimals, file, line, spaceBesideText);
        field.Number.SetSteps(step: null, FreeDragStep, keyStep: 1);
        return field;
    }

    private static State Add(Ui ui, string name, double min, double max, double? step, int decimals, bool followsTyping, string file, int line)
    {
        var field = Add(ui, name, decimals, file, line);
        field.Number.SetRange(min, max, step);
        field.TakesOnlyIntegers = decimals == 0;

        if (followsTyping)
        {
            field.FollowTyping();
        }

        return field;
    }

    /// <summary>Adds a field. The caller sets the limits or steps of <see cref="State.Number"/>, updates it with the value of the view, and calls <see cref="State.Show"/>.</summary>
    internal static State Add(Ui ui, string name, int decimals, string file, int line, int spaceBesideText = Theme.Spacing)
    {
        var field = TextFieldControl.Add<State>(ui, Role.NumberField, name, placeholder: string.Empty, TextSize.Normal, file, line, spaceBesideText);
        field.Decimals = decimals;
        return field;
    }
}
