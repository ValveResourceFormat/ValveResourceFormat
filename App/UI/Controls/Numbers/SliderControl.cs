using System.Drawing;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Bar with a round knob that the user drags to a number.</summary>
public static class SliderControl
{
    /// <summary>Layout options without space at the sides, so that the knob begins and ends where a field does.</summary>
    internal static LayoutStyle Style { get; } = new() { Width = Sizing.Grow, Padding = Theme.FramePadding with { Left = 0, Right = 0 } };

    /// <summary>State of a slider. Derived classes look different, or have another direction.</summary>
    internal class State : Control
    {
        /// <summary>Height of the bar in pixels at 100% scale.</summary>
        private const int BarHeight = 6;

        /// <summary>Width and height of the knob in pixels at 100% scale.</summary>
        protected const int KnobSize = 14;

        /// <summary>Height of a tick mark below the knob in pixels at 100% scale.</summary>
        private const int TickHeight = 4;

        public EditedNumber Number { get; } = new();

        /// <inheritdoc cref="Ui.FieldSize"/>
        public Size FieldSize { get; set; }

        /// <summary>Whether a tick mark below the bar shows each number that the user can choose.</summary>
        public bool HasTicks { get; set; }

        /// <summary>Whether the slider uses the arrow keys, Home and End.</summary>
        public bool TakesKeys { get; set; } = true;

        /// <summary>Distance in pixels from the left edge of the knob to the pointer that holds the knob.</summary>
        private int GrabbedAt;

        /// <summary>Distance in pixels that the knob can move.</summary>
        private int FreeWidth => Math.Max(Place.Width - Scale.ToPixels(KnobSize), 0);

        /// <summary>Place of the knob in pixels of the window. A number outside of the limits shows at the end.</summary>
        protected Rectangle Knob
        {
            get
            {
                var range = Number.Largest - Number.Smallest;
                var part = range > 0 ? Math.Clamp((Number.Value - Number.Smallest) / range, 0, 1) : 0;
                var size = Scale.ToPixels(KnobSize);
                return new Rectangle(Place.X + (int)Math.Round(part * FreeWidth), Place.Y + (Place.Height - size) / 2, size, size);
            }
        }

        public override NumberInRange? NumberInRange => new NumberInRange(Number.Value, Number.Smallest, Number.Largest, IsWhole: false);

        /// <summary>Name for the tooltip. Empty when the row shows the name.</summary>
        protected override ReadOnlySpan<char> HiddenText => Name;

        public override bool IsInteractive => true;

        public override bool DragsOutside => true;

        public override PointerShape PointerShape => PointerShape.Hand;

        /// <summary>Measures a slider as large as a field, which can shrink to the knob.</summary>
        public override Measurement Measure(int width)
        {
            var knobSize = Scale.ToPixels(KnobSize);
            return new Measurement(Math.Clamp(width, knobSize, FieldSize.Width), FieldSize.Height, knobSize);
        }

        public override void ClearResult() => Number.ClearResult();

        public override bool OnInput(Ui ui, in InputEvent input)
        {
            switch (input.Kind)
            {
                case InputKind.ButtonPressed:
                    Number.BeginDrag();
                    Grab(input.Position);
                    MoveKnob(input.Position);
                    return true;

                case InputKind.PointerMoved when Number.IsDragged:
                    MoveKnob(input.Position);
                    return Number.IsChanged;

                case InputKind.ButtonReleased or InputKind.FocusLost when Number.IsDragged:
                    Number.EndDrag();
                    return true;

                case InputKind.KeyPressed when Number.IsDragged && input.Key == Key.Escape:
                    Number.CancelDrag();
                    return true;

                case InputKind.KeyPressed when TakesKeys && input.Modifiers == KeyModifiers.None:
                    return PressKey(input.Key);

                default:
                    return false;
            }
        }

        /// <summary>Holds the knob where the pointer has pressed it, or in the middle after a press beside the knob.</summary>
        private void Grab(Point pointer)
        {
            var knob = Knob;
            GrabbedAt = knob.Contains(pointer) ? pointer.X - knob.X : knob.Width / 2;
        }

        /// <summary>Moves the knob along with the pointer.</summary>
        /// <param name="pointer">Position of the pointer in pixels of the window.</param>
        protected virtual void MoveKnob(Point pointer)
        {
            var left = pointer.X - GrabbedAt;

            if (left == Knob.X)
            {
                // Keep the exact number, which can be between two pixels
                return;
            }

            var distance = left - Place.X;
            var part = FreeWidth > 0 ? (double)distance / FreeWidth : 0;
            DragTo(GetNumber(part));
        }

        /// <summary>Changes the number to the one at the knob, which can be outside of the limits.</summary>
        protected virtual void DragTo(double number) => Number.DragTo(number);

        /// <summary>Changes the number to the one that a key or a tool has chosen.</summary>
        protected virtual void Choose(double number) => Number.Choose(number);

        /// <summary>Gets the number at a part of the range, from 0 to 1.</summary>
        private double GetNumber(double part) => double.Lerp(Number.Smallest, Number.Largest, part);

        protected virtual bool PressKey(Key key)
        {
            switch (key)
            {
                case Key.Left or Key.Down:
                    Choose(Number.Value - Number.KeyStep);
                    return true;

                case Key.Right or Key.Up:
                    Choose(Number.Value + Number.KeyStep);
                    return true;

                case Key.Home:
                    Choose(Number.Smallest);
                    return true;

                case Key.End:
                    Choose(Number.Largest);
                    return true;

                default:
                    return false;
            }
        }

        public override bool OnAction(Ui ui, ControlAction action, string? value)
        {
            switch (action)
            {
                case ControlAction.Set when EditedNumber.TryParse(value, isWhole: false, out var part):
                    // Calls SetHeld of the owner also for the same number. The next build ends the drag.
                    Number.BeginDrag();
                    Choose(GetNumber(part));
                    return true;

                case ControlAction.Increment:
                    return PressKey(Key.Right);

                case ControlAction.Decrement:
                    return PressKey(Key.Left);

                default:
                    return false;
            }
        }

        public override void Draw(Painter painter)
        {
            var theme = Theme.Current;
            var isDisabled = Look.State == ControlState.Disabled;
            var color = isDisabled ? theme.Border : theme.Accent;
            var barColor = isDisabled ? theme.DisabledButton : theme.Border;

            var knob = Knob;
            var barHeight = Scale.ToPixels(BarHeight);
            var bar = Place with { Y = Place.Y + (Place.Height - barHeight) / 2, Height = barHeight };

            painter.Box(bar, barColor, BarHeight);
            painter.Box(bar with { Width = knob.X + knob.Width / 2 - bar.X }, color, BarHeight);
            painter.Box(knob, color, KnobSize);

            if (HasTicks)
            {
                DrawTicks(painter, knob);
            }

            if (Look.HasFocusRing)
            {
                painter.FocusFrame(knob, KnobSize);
            }
        }

        /// <summary>Draws a line below the middle of the knob for each step.</summary>
        private void DrawTicks(Painter painter, Rectangle knob)
        {
            var count = (int)Math.Round((Number.Largest - Number.Smallest) / Number.DragStep);
            var left = Place.X + (knob.Width - painter.LineWidth) / 2;
            var top = knob.Bottom + painter.LineWidth;

            for (var i = 0; i <= count; i++)
            {
                var x = left + (int)Math.Round((double)i / count * FreeWidth);
                painter.Box(new Rectangle(x, top, painter.LineWidth, Scale.ToPixels(TickHeight)), Theme.TickMark);
            }
        }
    }

    /// <summary>Shows a slider, which takes a share of the free width.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for the tooltip and automation. Empty in a row or column that has a name.</param>
    /// <param name="value">Number of the slider, replaced after each change by the user.</param>
    /// <param name="min">Number at the left end.</param>
    /// <param name="max">Number at the right end.</param>
    /// <param name="step">Distance between two numbers that the user can set, counted from 0. Null for any number, where a drag goes in steps of 1, 0.1 or 0.01.</param>
    /// <param name="keyStep">Change by an arrow key, or null for <paramref name="step"/>.</param>
    /// <param name="hasTicks">Whether a tick mark below the bar shows each step.</param>
    /// <returns>Whether the user changed the number.</returns>
    public static bool Slider(this Ui ui, string name, ref float value, double min, double max, double? step = null, double? keyStep = null, bool hasTicks = false, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var slider = Add<State>(ui, name, Style, file, line);
        slider.Number.SetRange(min, max, step, keyStep);
        slider.HasTicks = hasTicks;
        return slider.Number.Update(ref value, slider.IsHeld);
    }

    /// <param name="takesKeys">Whether the slider uses the arrow keys, Home and End. False leaves them to the shortcuts of the view.</param>
    /// <inheritdoc cref="Slider(Ui, string, ref float, double, double, double?, double?, bool, string, int)"/>
    public static void Slider(this Ui ui, string name, IValue<float> value, double min, double max, double? step = null, double? keyStep = null, bool takesKeys = true, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var slider = Add<State>(ui, name, Style, file, line);
        slider.Number.SetRange(min, max, step, keyStep);
        slider.TakesKeys = takesKeys;
        slider.Number.Update(value, slider.IsHeld);
    }

    /// <summary>Adds a slider. The caller then sets the range of <see cref="State.Number"/>, and updates it with the value of the view.</summary>
    internal static T Add<T>(Ui ui, string name, in LayoutStyle style, string file, int line) where T : State, new()
    {
        var slider = ui.Add<T>(Role.Slider, name, file, line, style);
        slider.FieldSize = ui.FieldSize;
        return slider;
    }
}
