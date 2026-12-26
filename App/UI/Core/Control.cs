using System.Drawing;
using Source2Viewer.UI.Drawing;

namespace Source2Viewer.UI.Core;

/// <summary>
/// A control of a page, which keeps its state from one build to the next. Those with a state or look of their own
/// inherit from it.
/// </summary>
internal class Control : Node
{
    public Role Role { get; set; }

    /// <summary>Name for automation and screen readers, which some controls also show.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Index of the control in the <see cref="Layout"/> of the current build.</summary>
    public int Element { get; set; }

    /// <summary>Place in the window in pixels, as the last build painted it.</summary>
    public Rectangle Place { get; private set; }

    /// <summary>The part of the window outside of which the control is cut.</summary>
    public Rectangle Clip { get; private set; }

    /// <summary>
    /// Measures the content. Runs only for a control without children, once for the width without a limit, and once for
    /// the height at the width that the control got.
    /// </summary>
    /// <param name="width">Largest width in pixels.</param>
    public virtual Measurement Measure(int width) => default;

    /// <summary>Paints the control at its <see cref="Place"/>, before everything inside of it.</summary>
    public virtual void Draw(Painter painter)
    {
    }

    public void SetPlace(Rectangle place, Rectangle clip)
    {
        Place = place;
        Clip = clip;
    }
}
