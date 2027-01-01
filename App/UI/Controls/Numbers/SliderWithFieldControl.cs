using System.Drawing;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Slider with a number field at the right, which takes numbers beyond the slider.</summary>
public static class SliderWithFieldControl
{
    /// <summary>Width of the field in pixels at 100% scale, for about five digits.</summary>
    private const int FieldWidth = 52;

    /// <summary>Number of decimal places that the field shows, unless the number is whole.</summary>
    private const int Decimals = 2;

    /// <summary>Slider whose range widens to include the number.</summary>
    private sealed class State : SliderControl.State
    {
        /// <summary>Left end before the last change of the user, or infinity before the first change.</summary>
        private double KeptSmallest = double.PositiveInfinity;

        /// <summary>Right end before the last change of the user, or negative infinity before the first change.</summary>
        private double KeptLargest = double.NegativeInfinity;

        /// <summary>Whether the user dragged the slider or the field at the last build.</summary>
        private bool WasDragged;

        /// <summary>Whether the slider is wide enough for the knob. A narrower one doesn't show.</summary>
        private bool HasKnob => Place.Width >= Knob.Width;

        /// <summary>Measures a slider that can shrink to nothing, because the field still shows the number.</summary>
        public override Measurement Measure(int width) => base.Measure(width) with { SmallestWidth = 0, UnbrokenWidth = 0 };

        public override bool TakesFocus => HasKnob;

        public override Rectangle PointerPlace => HasKnob ? base.PointerPlace : Rectangle.Empty;

        public override void Draw(Painter painter)
        {
            if (HasKnob)
            {
                base.Draw(painter);
            }
        }

        /// <summary>Sets the range of the slider, and the steps of both. Call in each build, after the update of both numbers.</summary>
        /// <param name="min">Number at the left end, unless the slider is wider.</param>
        /// <param name="max">Number at the right end, unless the slider is wider.</param>
        /// <param name="step">Distance between two numbers that the user can set, or null for any number.</param>
        /// <param name="typed">Number of the field.</param>
        /// <param name="wasPending">Whether a viewer could still limit the number from before this build.</param>
        public void Widen(double min, double max, double? step, EditedNumber typed, bool wasPending)
        {
            var isDragged = Number.IsDragged || typed.IsDragged;
            var isChanged = Number.IsChanged || typed.IsChanged;

            if ((isDragged || isChanged) && !WasDragged && !wasPending)
            {
                // Not the range with the new number, which a viewer can still limit
                KeptSmallest = Number.Smallest;
                KeptLargest = Number.Largest;
            }

            WasDragged = isDragged;
            min = Math.Min(min, KeptSmallest);
            max = Math.Max(max, KeptLargest);

            if (Number.IsDragged)
            {
                // The ends stay below the knob that the user holds
                min = Math.Min(min, Number.Smallest);
                max = Math.Max(max, Number.Largest);
            }

            // A file can have any number
            if (double.IsFinite(typed.Value))
            {
                min = Math.Min(min, typed.Value);
                max = Math.Max(max, typed.Value);
            }

            Number.SetRange(min, max, step);
            typed.SetSteps(step, Number.DragStep, Number.KeyStep);
        }
    }

    /// <summary>
    /// Shows a slider with a number field, which take a share of the free width. The slider shrinks first.
    /// The field takes any number, and one beyond an end of the slider moves that end for good.
    /// </summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for the tooltip and automation. Empty in a row or column that has a name.</param>
    /// <param name="value">Number of both controls, replaced after each change by the user.</param>
    /// <param name="min">Number at the left end.</param>
    /// <param name="max">Number at the right end.</param>
    /// <param name="isWhole">Whether the user can only set whole numbers.</param>
    /// <returns>Whether the user changed the number. A typed one counts after Enter or when the field loses the focus.</returns>
    public static bool SliderWithField(this Ui ui, string name, ref float value, double min, double max, bool isWhole = false, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var (slider, field) = Add(ui, name, isWhole, file, line);
        var isChanged = slider.Number.Update(ref value, slider.IsHeld);
        isChanged |= field.Number.Update(ref value, field.IsHeld);

        Show(ui, slider, field, min, max, isWhole, wasPending: false);
        return isChanged;
    }

    /// <inheritdoc cref="SliderWithField(Ui, string, ref float, double, double, bool, string, int)"/>
    public static void SliderWithField(this Ui ui, string name, IValue<float> value, double min, double max, bool isWhole = false, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var (slider, field) = Add(ui, name, isWhole, file, line);
        var wasPending = value.IsPending;
        slider.Number.Update(value, slider.IsHeld);
        field.Number.Update(value, field.IsHeld);

        Show(ui, slider, field, min, max, isWhole, wasPending);
    }

    private static (State Slider, NumberFieldControl.State Field) Add(Ui ui, string name, bool isWhole, string file, int line)
    {
        var decimals = isWhole ? 0 : Decimals;

        using (ui.OpenContainer(new LayoutStyle { Arrangement = Arrangement.Row, Width = Sizing.Grow, Gap = Theme.SmallSpacing }, file, line))
        {
            var slider = SliderControl.Add<State>(ui, name, SliderControl.Style, file, line);

            using (ui.OpenContainer(new LayoutStyle { Width = Sizing.Fixed(FieldWidth) }, file, line))
            {
                var field = NumberFieldControl.Add(ui, name, decimals, file, line);
                return (slider, field);
            }
        }
    }

    /// <summary>Sets the range and the text after the update of both numbers.</summary>
    private static void Show(Ui ui, State slider, NumberFieldControl.State field, double min, double max, bool isWhole, bool wasPending)
    {
        double? step = isWhole ? 1 : null;
        slider.Widen(min, max, step, field.Number, wasPending);
        field.Show(ui);
    }
}
