using System.Drawing;

namespace ValveResourceFormat.App.Graphs;

/// <summary>Place of the pointer over a graph, and the press that it belongs to.</summary>
/// <param name="Position">Pixel of the picture under the pointer, or null elsewhere. Outside of the picture during a drag.</param>
/// <param name="Press">Number of the press whose button is held, or 0 without one.</param>
/// <param name="IsDragged">Whether the pointer has moved by the drag distance since the press.</param>
/// <param name="HasCtrl">Whether Ctrl was held with the last movement of a drag.</param>
internal sealed record class GraphPointerState(Point? Position, int Press = 0, bool IsDragged = false, bool HasCtrl = false);
