using System.Drawing;

namespace ValveResourceFormat.UI.Drawing;

/// <summary>Two shades of a hue in a graph.</summary>
/// <param name="Signal">Bright shade of wires, sockets, files and annotations.</param>
/// <param name="Category">Muted shade of the header of a node, below the text.</param>
public readonly record struct GraphHueColors(Color Signal, Color Category);
