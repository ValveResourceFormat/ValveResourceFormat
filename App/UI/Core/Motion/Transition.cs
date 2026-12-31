namespace ValveResourceFormat.UI.Core;

/// <summary>Short change of a picture over time, which begins fast and ends slowly. The default value is one that has ended.</summary>
/// <param name="End">Time at which the transition ends.</param>
internal readonly record struct Transition(TimeSpan End)
{
    public static readonly TimeSpan Length = TimeSpan.FromMilliseconds(120);

    /// <summary>Starts a transition, which has ended already while the system or the user turns them off.</summary>
    public static Transition Start(Ui ui)
        => ui.InputSettings.RunsTransitions ? new Transition(ui.Time + Length) : default;

    public bool IsRunning(TimeSpan time) => time < End;

    /// <summary>Gets the part of the change that is left, from 1 at the start to 0 at the end.</summary>
    public float GetRest(TimeSpan time)
    {
        if (!IsRunning(time))
        {
            return 0;
        }

        var rest = (float)((End - time) / Length);
        return rest * rest * rest;
    }

    /// <summary>Gets the part of the change that is left, and requests the next frame while the transition runs.</summary>
    public float Update(Ui ui)
    {
        if (IsRunning(ui.Time))
        {
            ui.WakeAt(ui.Time);
        }

        return GetRest(ui.Time);
    }
}
