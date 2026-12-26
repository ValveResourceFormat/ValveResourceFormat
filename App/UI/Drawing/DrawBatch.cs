using Source2Viewer.UI.Core;

namespace Source2Viewer.UI.Drawing;

/// <summary>Rectangles that follow each other in a <see cref="DrawList"/> and can be drawn with one call.</summary>
/// <param name="First">Index of the first rectangle.</param>
/// <param name="Count">How many rectangles there are.</param>
/// <param name="Viewport">Owner of the picture in the rectangles with <see cref="TextureKind.Picture"/>, or null when there are none.</param>
public readonly record struct DrawBatch(int First, int Count, IViewport? Viewport);
