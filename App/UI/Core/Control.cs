using System.Drawing;
using Source2Viewer.UI.Drawing;

namespace Source2Viewer.UI.Core;

/// <summary>Control that keeps state between builds. Controls with more state or a custom look are derived classes.</summary>
internal class Control : Node
{
    public Role Role { get; set; }

    /// <summary>Name for automation and screen readers, which some controls also show.</summary>
    public virtual string Name { get; set; } = string.Empty;

    /// <summary>Index of the control in the <see cref="Layout"/> of the current build.</summary>
    public int Element { get; set; }

    public bool IsEnabled { get; set; }

    /// <summary>Whether the control takes the pointer and the focus.</summary>
    public bool IsInteractive => Role == Role.Button;

    /// <summary>Whether a click or a key pressed the control. True only in the build with that input.</summary>
    public bool IsClicked { get; set; }

    /// <summary>Look for <see cref="Draw"/>.</summary>
    public ControlLook Look { get; set; }

    /// <summary>Look from <see cref="Ui.NextLooks"/>, or null to follow the input.</summary>
    public ControlLook? FixedLook { get; set; }

    /// <summary>Place in pixels of the window, from the last painted build.</summary>
    public Rectangle Place { get; private set; }

    /// <summary>Clip rectangle in pixels of the window, from the last painted build.</summary>
    public Rectangle Clip { get; private set; }

    /// <summary>
    /// Measures the content of a control without children.
    /// Called once for the width without a limit, and once for the height at the final width.
    /// </summary>
    /// <param name="width">Largest width in pixels, or <see cref="int.MaxValue"/> without a limit.</param>
    public virtual Measurement Measure(int width) => default;

    /// <summary>Paints the control at <see cref="Place"/>, before the controls inside.</summary>
    public virtual void Draw(Painter painter)
    {
    }

    /// <summary>Handles a pressed key while the control has the focus.</summary>
    /// <returns>Whether the control used the key, so that nothing else does.</returns>
    public virtual bool OnInput(in InputEvent input) => false;

    public void SetPlace(Rectangle place, Rectangle clip)
    {
        Place = place;
        Clip = clip;
    }
}
