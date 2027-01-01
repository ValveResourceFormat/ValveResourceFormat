using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.UI.Drawing;

/// <summary>Consecutive rectangles of a <see cref="DrawList"/> for one instanced draw call.</summary>
/// <param name="First">Index of the first rectangle.</param>
/// <param name="Count">Number of rectangles.</param>
/// <param name="Source">The <see cref="IViewport"/> for rectangles with <see cref="TextureKind.Picture"/>, or the <see cref="Image"/> for one with <see cref="TextureKind.Image"/>. Null without any.</param>
public readonly record struct DrawBatch(int First, int Count, object? Source);
