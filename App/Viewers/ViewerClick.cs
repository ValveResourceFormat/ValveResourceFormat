using System.Drawing;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Click with the left or right button in a 3D view.</summary>
/// <param name="Position">Pixel of the picture where the button went down, or null for the middle of the picture.</param>
/// <param name="HasCtrl">Whether Ctrl was held.</param>
/// <param name="IsDouble">Whether this is the second press of a double click with the left button, which counts before the release.</param>
internal readonly record struct ViewerClick(Point? Position, bool HasCtrl, bool IsDouble);
