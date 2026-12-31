using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Slider for the position in a sound, which a drag sets without steps.</summary>
public static class TimeSliderControl
{
    /// <summary>Format of the position for <see cref="TimeFormat"/>, with hundredths of a second.</summary>
    public const string PositionFormat = @"mm\:ss\.ff";

    /// <summary>State of a slider for a time, with <see cref="SliderControl.State.Number"/> in seconds.</summary>
    internal class State : SliderControl.State
    {
        /// <summary>Position, with hours when the length has some.</summary>
        public override string? Value
            => TimeFormat.Format(TimeSpan.FromSeconds(Number.Value), hasHours: Number.Largest >= TimeSpan.SecondsPerHour, PositionFormat);

        public State()
        {
            TakesKeys = false;
        }

        protected override void DragTo(double number) => Number.Choose(number);

        /// <summary>Writes a change of the user to the position, or else reads the position. Call in each build.</summary>
        /// <param name="position">Position in the sound.</param>
        /// <param name="length">Length of the sound.</param>
        /// <returns>Whether the user changed the position.</returns>
        public bool Update(ref TimeSpan position, TimeSpan length)
        {
            Number.SetRange(0, length.TotalSeconds);
            var seconds = position.TotalSeconds;
            var isChanged = Number.Update(ref seconds, IsHeld);

            if (isChanged)
            {
                position = TimeSpan.FromSeconds(seconds);
            }

            return isChanged;
        }
    }

    /// <summary>Shows a slider for the position in a sound, which takes a share of the free width. The keys are left to the shortcuts of the view.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for the tooltip and automation.</param>
    /// <param name="position">Position in the sound, replaced after each change by the user.</param>
    /// <param name="length">Length of the sound.</param>
    /// <returns>Whether the user changed the position.</returns>
    public static bool TimeSlider(this Ui ui, string name, ref TimeSpan position, TimeSpan length, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var slider = SliderControl.Add<State>(ui, name, SliderControl.Style, file, line);
        return slider.Update(ref position, length);
    }
}
