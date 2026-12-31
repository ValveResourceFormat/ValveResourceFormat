using System.Drawing;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Slider for one number of a color, whose bar shows the color of each position.</summary>
public static class ColorSliderControl
{
    private sealed class State : SliderControl.State
    {
        /// <summary>Height of the bar in pixels at 100% scale.</summary>
        private const int ColorBarHeight = 10;

        public HsvColor PickedColor { get; set; }

        public HsvPart Part { get; set; }

        public override void Draw(Painter painter)
        {
            var knob = Knob;
            var barHeight = Scale.ToPixels(ColorBarHeight);
            var bar = Place with { Y = Place.Y + (Place.Height - barHeight) / 2, Height = barHeight };
            var middle = bar.X + bar.Width / 2;

            // The middle of the knob never reaches the round ends, which have one color each
            painter.Box(bar with { Width = middle - bar.X }, GetColor(0), ColorBarHeight);
            painter.Box(Rectangle.FromLTRB(middle, bar.Top, bar.Right, bar.Bottom), GetColor(1), ColorBarHeight);
            DrawGradient(painter, Rectangle.Inflate(bar, -knob.Width / 2, 0));

            var color = PickedColor.ToColor();
            painter.Box(knob, color, KnobSize);
            painter.Border(knob, Theme.Invert(color), Theme.ColorMarkWidth, KnobSize);

            if (Look.HasFocusRing)
            {
                painter.FocusOutline(knob, KnobSize);
            }
        }

        private void DrawGradient(Painter painter, Rectangle place)
        {
            // Saturation and value change all channels evenly from one end to the other
            var count = Part == HsvPart.Hue ? HsvColor.HueParts : 1;

            for (var i = 0; i < count; i++)
            {
                var left = place.X + place.Width * i / count;
                var right = place.X + place.Width * (i + 1) / count;
                var leftColor = GetColor((float)i / count);
                var rightColor = GetColor((float)(i + 1) / count);

                painter.Gradient(Rectangle.FromLTRB(left, place.Top, right, place.Bottom), leftColor, rightColor, leftColor, rightColor);
            }
        }

        /// <summary>Gets the color that the user would pick at a part of the bar, from 0 to 1.</summary>
        private Color GetColor(float number) => PickedColor.With(Part, number).ToColor();
    }

    /// <summary>Shows a slider for one number of a color, which takes a share of the free width.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for the tooltip and automation. Empty in a row that has a name.</param>
    /// <param name="color">Color of the knob, replaced after each change by the user.</param>
    /// <param name="part">Number of the color that the slider changes.</param>
    /// <returns>Whether the user changed the number.</returns>
    public static bool ColorSlider(this Ui ui, string name, ref HsvColor color, HsvPart part, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var slider = SliderControl.Add<State>(ui, name, SliderControl.Style, file, line);
        slider.Number.SetRange(0, 1);

        var number = color.Get(part);
        var isChanged = slider.Number.Update(ref number, slider.IsHeld);

        color = color.With(part, number);
        slider.PickedColor = color;
        slider.Part = part;
        return isChanged;
    }
}
