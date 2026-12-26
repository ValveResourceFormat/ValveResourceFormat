namespace ValveResourceFormat.UI.Core;

/// <summary>Size of the content of a control in pixels.</summary>
/// <param name="Width">Width that shows all of the content.</param>
/// <param name="Height">Height of the content at the requested width.</param>
/// <param name="SmallestWidth">Width that the control never shrinks below, such as the longest word of a text.</param>
internal readonly record struct Measurement(int Width, int Height, int SmallestWidth = 0);
