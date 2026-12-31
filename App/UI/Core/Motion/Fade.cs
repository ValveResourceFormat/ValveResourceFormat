using System.Drawing;

namespace ValveResourceFormat.UI.Core;

/// <summary>Value that changes between 0 and 1 in a transition, such as the opacity of a highlight.</summary>
internal struct Fade
{
    private bool IsOn;

    /// <summary>Value of <see cref="Strength"/> at the start of <see cref="Transition"/>.</summary>
    private float StartStrength;

    private Transition Transition;

    /// <summary>Value for the time of the last <see cref="Update"/>, from 0 to 1.</summary>
    public float Strength { get; private set; }

    /// <summary>Changes the strength for the time of the frame. Call in each painted build.</summary>
    /// <param name="ui">Builder of the window.</param>
    /// <param name="isOn">Whether the strength is 1 in the end.</param>
    /// <param name="isAtOnce">Whether to change without a transition, and to end a running one.</param>
    public void Update(Ui ui, bool isOn, bool isAtOnce = false)
    {
        if (isOn != IsOn)
        {
            IsOn = isOn;
            StartStrength = Strength;
            Transition = Transition.Start(ui);
        }

        if (isAtOnce)
        {
            Transition = default;
        }

        var target = isOn ? 1f : 0f;
        Strength = float.Lerp(target, StartStrength, Transition.Update(ui));
    }

    /// <summary>Makes an opaque color as transparent as the highlight.</summary>
    public readonly Color Apply(Color color) => Color.FromArgb((int)MathF.Round(Strength * 255), color);
}
