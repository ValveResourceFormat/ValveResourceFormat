using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.UI.Drawing;

/// <summary>Consecutive rectangles of a <see cref="DrawList"/> for one instanced draw call.</summary>
/// <param name="First">Index of the first rectangle.</param>
/// <param name="Count">Number of rectangles.</param>
/// <param name="Viewport">Owner of the picture for rectangles with <see cref="TextureKind.Picture"/>, or null without any.</param>
public readonly record struct DrawBatch(int First, int Count, IViewport? Viewport);
