namespace ValveResourceFormat.UI.Core;

/// <summary>Turns of the wheel over a control that changes in whole steps.</summary>
internal struct WheelNotches
{
    /// <summary>Parts of a notch that the wheel turned since the last whole one.</summary>
    private float Rest;

    /// <summary>Adds a turn of the wheel. The parts of a touchpad or fine wheel add up.</summary>
    /// <param name="notches">Notches that the wheel turned, which can be a part of one.</param>
    /// <returns>Number of whole notches, with the sign of the turn.</returns>
    public int Turn(float notches)
    {
        Rest += notches;
        var whole = (int)Rest;
        Rest -= whole;
        return whole;
    }

    /// <summary>Forgets the parts so far.</summary>
    public void Reset() => Rest = 0;
}
