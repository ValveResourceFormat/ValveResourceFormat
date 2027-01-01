using SkiaSharp;

namespace ValveResourceFormat.App.Graphs;

/// <summary>Canvas and visible part of a graph for one picture.</summary>
/// <param name="Canvas">Canvas whose matrix maps the units of the graph to pixels.</param>
/// <param name="Visible">Part of the graph to draw, in units.</param>
/// <param name="Zoom">Zoom without the scale of the display, 1 for 100%, which decides about the details.</param>
/// <param name="PixelsPerUnit">Pixels of the picture for each unit.</param>
internal readonly record struct GraphFrame(SKCanvas Canvas, SKRect Visible, float Zoom, float PixelsPerUnit);
