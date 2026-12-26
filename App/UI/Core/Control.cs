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

    /// <summary>Place in pixels of the window, from the last build.</summary>
    public Rectangle Place { get; private set; }

    /// <summary>Clip rectangle in pixels of the window.</summary>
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

    public void SetPlace(Rectangle place, Rectangle clip)
    {
        Place = place;
        Clip = clip;
    }
}
