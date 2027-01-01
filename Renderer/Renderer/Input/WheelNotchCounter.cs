namespace ValveResourceFormat.Renderer.Input;

/// <summary>Adds up the small turns of a touchpad or fine wheel to whole notches.</summary>
internal sealed class WheelNotchCounter
{
    /// <summary>Turn of the wheel that is not a whole notch yet.</summary>
    private float Rest;

    /// <summary>Adds a turn of the wheel. A turn the other way drops the rest of the last one.</summary>
    /// <param name="notches">Notches that the wheel turned, positive away from the user.</param>
    /// <returns>Number of whole notches since the last one, negative towards the user.</returns>
    public int Count(float notches)
    {
        if (notches * Rest < 0f)
        {
            Rest = 0f;
        }

        Rest += notches;
        var wholeNotches = (int)Rest;
        Rest -= wholeNotches;

        return wholeNotches;
    }
}
