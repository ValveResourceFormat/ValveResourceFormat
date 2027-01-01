using System.Drawing;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Picture of a whole sound, in which the user chooses the position. Based on NAudio.WaveFormRenderer.</summary>
public static class WaveformControl
{
    private sealed class State : TimeSliderControl.State
    {
        /// <summary>Width of a bar in pixels at 100% scale.</summary>
        private const int BarWidth = 4;

        public WaveformPeaks? Peaks { get; set; }

        /// <summary>Position to show, which goes on while the user holds the button still.</summary>
        public TimeSpan ShownPosition { get; set; }

        public override bool TakesFocus => false;

        /// <summary>None, because a tooltip would cover the bars.</summary>
        protected override ReadOnlySpan<char> HiddenText => default;

        /// <summary>Takes only free space.</summary>
        public override Measurement Measure(int width) => default;

        public override void BeforeBuild() => Peaks = null;

        public override bool OnInput(Ui ui, in InputEvent input)
        {
            if (input.Kind == InputKind.ButtonPressed)
            {
                Page!.FocusMain();
            }

            return base.OnInput(ui, input);
        }

        /// <summary>Chooses the position below the pointer, or the closest end of the sound.</summary>
        protected override void MoveKnob(Point pointer) => Number.Choose(Number.Largest * (pointer.X - Place.X) / Place.Width);

        public override void Draw(Painter painter)
        {
            var theme = Theme.Current;

            var part = Number.Largest > 0 ? ShownPosition.TotalSeconds / Number.Largest : 0;

            // The column of pixels at the position counts as played, also at the start
            var playedWidth = Math.Min((int)(part * Place.Width) + 1, Place.Width);
            var played = Place with { Width = playedWidth };
            var rest = Rectangle.FromLTRB(played.Right, Place.Top, Place.Right, Place.Bottom);

            painter.ReplaceClip(Rectangle.Intersect(Clip, played));
            DrawBars(painter, theme.Accent, Theme.WaveformMiddle);

            painter.ReplaceClip(Rectangle.Intersect(Clip, rest));
            DrawBars(painter, Theme.WaveformMiddle, Theme.WaveformRest);
        }

        /// <summary>Draws all bars, each with two gradients between the ends and the zero line.</summary>
        private void DrawBars(Painter painter, Color end, Color middle)
        {
            var count = Math.Max(Place.Width / painter.Scale.ToPixels(BarWidth), 1);
            var zeroLine = Place.Y + Place.Height / 2;

            for (var i = 0; i < count; i++)
            {
                var left = Place.X + Place.Width * i / count;
                var right = Place.X + Place.Width * (i + 1) / count;
                var (lowest, highest) = Peaks!.GetBar(i, count);
                var top = zeroLine - (int)(highest * Place.Height / 2);
                var bottom = zeroLine - (int)(lowest * Place.Height / 2);

                if (top < zeroLine)
                {
                    painter.Gradient(Rectangle.FromLTRB(left, top, right, zeroLine), end, end, middle, middle);
                }

                if (bottom > zeroLine)
                {
                    painter.Gradient(Rectangle.FromLTRB(left, zeroLine, right, bottom), middle, middle, end, end);
                }
            }
        }
    }

    /// <summary>
    /// Shows the waveform of a sound, and grows into all free space in both directions.
    /// A press gives the focus to the main control of the page.
    /// </summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for automation.</param>
    /// <param name="peaks">Waveform of the sound.</param>
    /// <param name="position">Position in the sound, replaced after each change by the user.</param>
    /// <param name="length">Length of the sound.</param>
    /// <returns>Whether the user changed the position.</returns>
    public static bool Waveform(this Ui ui, string name, WaveformPeaks peaks, ref TimeSpan position, TimeSpan length, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var style = new LayoutStyle { Width = Sizing.Grow, Height = Sizing.Grow };
        var waveform = SliderControl.Add<State>(ui, name, style, file, line);
        waveform.Peaks = peaks;
        var isChanged = waveform.Update(ref position, length);
        waveform.ShownPosition = position;
        return isChanged;
    }
}
