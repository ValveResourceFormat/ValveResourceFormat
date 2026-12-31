using System.Drawing;
using System.Globalization;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Area with all colors of one hue, where the user picks saturation and value.</summary>
public static class ColorAreaControl
{
    private sealed class State : Control
    {
        /// <summary>Width before growing into free space, and height, in pixels at 100% scale.</summary>
        private const int Size = 240;

        /// <summary>Width and height of the ring around the picked color, in pixels at 100% scale.</summary>
        private const int RingSize = 12;

        /// <summary>Number from the left to the right edge.</summary>
        public EditedNumber SaturationNumber { get; } = new();

        /// <summary>Number from the bottom to the top edge.</summary>
        public EditedNumber ValueNumber { get; } = new();

        public HsvColor PickedColor { get; set; }

        /// <summary>Saturation and value with a space between.</summary>
        public override string? Value => string.Create(CultureInfo.InvariantCulture, $"{PickedColor.Saturation} {PickedColor.Value}");

        protected override ReadOnlySpan<char> HiddenText => Name;

        public override bool DragsOutside => true;

        public override bool IsInteractive => true;

        public override PointerShape PointerShape => PointerShape.Cross;

        public State()
        {
            SaturationNumber.SetRange(0, 1);
            ValueNumber.SetRange(0, 1);
        }

        public override Measurement Measure(int width)
        {
            var size = Scale.ToPixels(Size);
            return new Measurement(Math.Min(width, size), size);
        }

        public override void ClearResult()
        {
            SaturationNumber.ClearResult();
            ValueNumber.ClearResult();
        }

        public override bool OnInput(Ui ui, in InputEvent input)
        {
            switch (input.Kind)
            {
                case InputKind.ButtonPressed:
                    SaturationNumber.BeginDrag();
                    ValueNumber.BeginDrag();
                    MoveRing(input.Position);
                    return true;

                case InputKind.PointerMoved when ValueNumber.IsDragged:
                    MoveRing(input.Position);
                    return SaturationNumber.IsChanged || ValueNumber.IsChanged;

                case InputKind.ButtonReleased or InputKind.FocusLost when ValueNumber.IsDragged:
                    SaturationNumber.EndDrag();
                    ValueNumber.EndDrag();
                    return true;

                case InputKind.KeyPressed when ValueNumber.IsDragged && input.Key == Key.Escape:
                    SaturationNumber.CancelDrag();
                    ValueNumber.CancelDrag();
                    return true;

                case InputKind.KeyPressed when input.Modifiers == KeyModifiers.None:
                    return PressKey(input.Key);

                default:
                    return false;
            }
        }

        /// <summary>Moves the middle of the ring to the pointer, or to the closest edge.</summary>
        private void MoveRing(Point pointer)
        {
            SaturationNumber.Choose((double)(pointer.X - Place.X) / (Place.Width - 1));
            ValueNumber.Choose(1 - (double)(pointer.Y - Place.Y) / (Place.Height - 1));
        }

        private bool PressKey(Key key)
        {
            switch (key)
            {
                case Key.Left:
                    SaturationNumber.Move(-1);
                    return true;

                case Key.Right:
                    SaturationNumber.Move(1);
                    return true;

                case Key.Down:
                    ValueNumber.Move(-1);
                    return true;

                case Key.Up:
                    ValueNumber.Move(1);
                    return true;

                default:
                    return false;
            }
        }

        public override void Draw(Painter painter)
        {
            painter.Gradient(Place, Color.White, HsvColor.GetPureColor(PickedColor.Hue), Color.Black, Color.Black);

            if (Look.HasFocusRing)
            {
                painter.FocusFrame(Place, radius: 0);
            }

            var size = Scale.ToPixels(RingSize);
            var x = Place.X + (int)MathF.Round(PickedColor.Saturation * (Place.Width - 1));
            var y = Place.Y + (int)MathF.Round((1 - PickedColor.Value) * (Place.Height - 1));
            var ring = new Rectangle(x - size / 2, y - size / 2, size, size);

            painter.ClipTo(Place);
            painter.Border(ring, Theme.Invert(PickedColor.ToColor()), Theme.ColorMarkWidth, RingSize);
        }
    }

    /// <summary>Shows an area with saturation from left to right, and value from bottom to top. Takes a share of the free width.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for the tooltip and automation.</param>
    /// <param name="color">Color of the ring, replaced after each change by the user. The hue stays.</param>
    /// <returns>Whether the user changed the color.</returns>
    public static bool ColorArea(this Ui ui, string name, ref HsvColor color, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var area = ui.Add<State>(Role.Slider, name, file, line, new LayoutStyle { Width = Sizing.Grow });

        var saturation = color.Saturation;
        var value = color.Value;
        var isChanged = area.SaturationNumber.Update(ref saturation, area.IsHeld);
        isChanged |= area.ValueNumber.Update(ref value, area.IsHeld);

        color = color with { Saturation = saturation, Value = value };
        area.PickedColor = color;
        return isChanged;
    }
}
