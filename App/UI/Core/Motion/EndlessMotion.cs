namespace ValveResourceFormat.UI.Core;

/// <summary>Motion at a constant speed that starts over at the end, to show that something loads.</summary>
/// <param name="length">Time of one round.</param>
internal struct EndlessMotion(TimeSpan length)
{
    /// <summary>Part of the round that is done, from 0 to 1.</summary>
    public float Position { get; private set; }

    /// <summary>
    /// Moves on to the time of the frame, and requests the next one. Call in each painted build.
    /// Stands still out of sight, or while transitions are off.
    /// </summary>
    /// <param name="ui">Builder of the window.</param>
    /// <param name="control">Control that shows the motion.</param>
    public void Update(Ui ui, Control control)
    {
        if (!ui.InputSettings.RunsTransitions || !control.Place.IntersectsWith(control.Clip))
        {
            return;
        }

        Position = (float)(ui.Time.Ticks % length.Ticks) / length.Ticks;
        ui.WakeAt(ui.Time);
    }
}
