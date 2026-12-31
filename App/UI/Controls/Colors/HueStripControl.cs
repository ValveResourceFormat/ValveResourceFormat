using System.Drawing;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Vertical strip with all hues, where the user picks one.</summary>
public static class HueStripControl
{
    private sealed class State : SliderControl.State
    {
        /// <summary>Width of the strip in pixels at 100% scale.</summary>
        public const int Width = 24;

        /// <summary>Height of the frame around the picked hue, in pixels at 100% scale.</summary>
        private const int MarkHeight = 8;

        public override PointerShape PointerShape => PointerShape.Cross;

        /// <summary>Takes only the height of the row.</summary>
        public override Measurement Measure(int width) => default;

        /// <summary>Moves the middle of the frame to the pointer, or to the closest end.</summary>
        protected override void MoveKnob(Point pointer) => Number.Choose((double)(pointer.Y - Place.Y) / (Place.Height - 1));

        /// <summary>Moves the frame in the direction of the key. The hue grows downwards.</summary>
        protected override bool PressKey(Key key) => key switch
        {
            Key.Up => base.PressKey(Key.Down),
            Key.Down => base.PressKey(Key.Up),
            _ => base.PressKey(key),
        };

        public override void Draw(Painter painter)
        {
            for (var i = 0; i < HsvColor.HueParts; i++)
            {
                var top = Place.Y + Place.Height * i / HsvColor.HueParts;
                var bottom = Place.Y + Place.Height * (i + 1) / HsvColor.HueParts;
                var topColor = HsvColor.GetPureColor((float)i / HsvColor.HueParts);
                var bottomColor = HsvColor.GetPureColor((float)(i + 1) / HsvColor.HueParts);

                painter.Gradient(Rectangle.FromLTRB(Place.Left, top, Place.Right, bottom), topColor, topColor, bottomColor, bottomColor);
            }

            if (Look.HasFocusRing)
            {
                painter.FocusFrame(Place, radius: 0);
            }

            var hue = (float)Number.Value;
            var height = Scale.ToPixels(MarkHeight);
            var middle = Place.Y + (int)MathF.Round(hue * (Place.Height - 1));
            var mark = Place with { Y = middle - height / 2, Height = height };

            painter.ClipTo(Place);
            painter.Border(mark, Theme.Invert(HsvColor.GetPureColor(hue)), Theme.ColorMarkWidth);
        }
    }

    /// <summary>Shows a strip with the hues from top to bottom, as high as the row.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for the tooltip and automation.</param>
    /// <param name="color">Color with the hue of the mark, replaced after each change by the user. Saturation and value stay.</param>
    /// <returns>Whether the user changed the hue, which leaves a gray as it is.</returns>
    public static bool HueStrip(this Ui ui, string name, ref HsvColor color, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var style = new LayoutStyle { Width = Sizing.Fixed(State.Width), Height = Sizing.Grow };
        var strip = SliderControl.Add<State>(ui, name, style, file, line);
        strip.Number.SetRange(0, 1);

        var hue = color.Hue;
        var isChanged = strip.Number.Update(ref hue, strip.IsHeld);

        color = color with { Hue = hue };
        return isChanged;
    }
}
