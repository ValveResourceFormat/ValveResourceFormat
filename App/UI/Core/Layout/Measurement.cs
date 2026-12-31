namespace ValveResourceFormat.UI.Core;

/// <summary>Size of the content of a control in pixels.</summary>
/// <param name="Width">Width that shows all of the content.</param>
/// <param name="Height">Height of the content at the requested width.</param>
/// <param name="SmallestWidth">Width that the control never shrinks below, such as the widest character of a text.</param>
/// <param name="UnbrokenWidth">Width that keeps all words whole. All controls of a row shrink to this width before one gets narrower.</param>
internal readonly record struct Measurement(int Width, int Height, int SmallestWidth, int UnbrokenWidth)
{
    /// <summary>Creates the size of content without words to break.</summary>
    public Measurement(int width, int height, int smallestWidth = 0)
        : this(width, height, smallestWidth, smallestWidth)
    {
    }
}
