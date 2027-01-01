namespace ValveResourceFormat.UI.Controls;

/// <summary>Font size of a text that the user changes by keys and by the wheel.</summary>
internal struct TextZoom
{
    /// <summary>Change of the font size by a step, in points.</summary>
    private const float StepSize = 1.5f;

    /// <summary>Smallest font size in points, at which the shapes of words can still be told apart.</summary>
    private const float SmallestSize = 4;

    /// <summary>Limit that the font size stays below, in points.</summary>
    private const float SizeLimit = 300;

    /// <summary>Steps from <see cref="UsualSize"/>, negative for a smaller font.</summary>
    private int Steps;

    /// <summary>Parts of a notch that the wheel turned since the last step.</summary>
    private float TurnedNotches;

    /// <summary>Font size without zoom in points.</summary>
    public float UsualSize { get; set; }

    /// <summary>Font size with zoom in points.</summary>
    public readonly float Size => Math.Max(UsualSize + Steps * StepSize, SmallestSize);

    /// <summary>Makes the font larger by a step, unless it is as large as possible.</summary>
    public void Increase()
    {
        if (UsualSize + (Steps + 1) * StepSize < SizeLimit)
        {
            Steps++;
        }
    }

    /// <summary>Makes the font smaller by a step, unless it is as small as possible.</summary>
    public void Decrease()
    {
        if (Size > SmallestSize)
        {
            Steps--;
        }
    }

    /// <summary>Goes back to the usual size.</summary>
    public void Reset() => Steps = 0;

    /// <summary>Changes the font by a step for each notch of the wheel. The parts of a touchpad or fine wheel add up.</summary>
    /// <param name="notches">Notches that the wheel turned, positive for a larger font.</param>
    public void Turn(float notches)
    {
        TurnedNotches += notches;

        while (TurnedNotches >= 1)
        {
            TurnedNotches--;
            Increase();
        }

        while (TurnedNotches <= -1)
        {
            TurnedNotches++;
            Decrease();
        }
    }
}
