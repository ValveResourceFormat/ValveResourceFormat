namespace ValveResourceFormat.UI.Core;

/// <summary>Result of <see cref="Control.Slide"/>, in pixels.</summary>
/// <param name="Offset">Distance that the content moves to the left.</param>
/// <param name="VisibleWidth">Width of the content that shows, from the left edge of the control.</param>
internal readonly record struct ContentSlide(int Offset, int VisibleWidth);
