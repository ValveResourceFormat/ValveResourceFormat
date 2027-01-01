using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Bar that shows how much of some work is done.</summary>
public static class ProgressBarControl
{
    /// <summary>Height in pixels at 100% scale.</summary>
    private const int Height = 6;

    private sealed class State : Control
    {
        private EndlessMotion Motion = new(TimeSpan.FromSeconds(1.1));

        /// <summary>Part of the work that is done, from 0 to 1, or null when nobody knows.</summary>
        public float? Part { get; set; }

        /// <summary>Whether the bar lies over other content, which then shows beside the moving part.</summary>
        public bool IsOverlay { get; set; }

        public override NumberInRange? NumberInRange
            => Part is { } part ? new NumberInRange(part, Smallest: 0, Largest: 1, IsWhole: false) : null;

        public override void Animate(Ui ui)
        {
            if (Part == null)
            {
                Motion.Update(ui, this);
            }
        }

        public override void Draw(Painter painter)
        {
            if (!IsOverlay)
            {
                painter.Box(Place, Theme.Current.AppMiddle, Height / 2);
            }

            if (Part is { } part)
            {
                painter.Box(Place with { Width = (int)MathF.Round(Place.Width * part) }, Theme.Current.Accent, Height / 2);
                return;
            }

            var moving = Place with { X = Place.X + (int)(Place.Width * Motion.Position), Width = Place.Width / 8 };

            painter.ClipTo(Place);
            painter.Box(moving, Theme.Current.Accent, Height / 2);

            // Comes in at the left while going out at the right
            moving.X -= Place.Width;
            painter.Box(moving, Theme.Current.Accent, Height / 2);
        }
    }

    /// <summary>Shows a bar over the free width.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for automation.</param>
    /// <param name="part">Part of the work that is done, from 0 to 1. Null for work without a known end, which shows a short part that moves to the right.</param>
    /// <param name="isOverlay">Whether the bar lies over other content, and draws only the part and no background.</param>
    public static void ProgressBar(this Ui ui, string name, float? part, bool isOverlay = false, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var bar = ui.Add<State>(Role.ProgressBar, name, file, line, new LayoutStyle { Width = Sizing.Grow, Height = Sizing.Fixed(Height) });
        bar.Part = part;
        bar.IsOverlay = isOverlay;
    }
}
