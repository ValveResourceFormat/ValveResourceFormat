using System.Drawing;
using System.Linq;
using SkiaSharp;
using ValveResourceFormat.Graphs;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Graphs;

/// <summary>Colors of a theme for drawing a graph with Skia.</summary>
/// <param name="theme">Theme of the colors, which also chooses the icons.</param>
internal sealed class GraphPalette(Theme theme)
{
    private readonly SKColor[] Signals = [.. theme.Graph.Hues.Select(static hue => Convert(hue.Signal))];
    private readonly SKColor[] Categories = [.. theme.Graph.Hues.Select(static hue => Convert(hue.Category))];
    private readonly SKColor[] BodyTints = [.. theme.Graph.Hues.Select(hue => Convert(theme.GetGraphBodyTint(hue)))];

    public Theme Theme { get; } = theme;

    public SKColor Canvas { get; } = Convert(theme.AppMiddle);
    public SKColor NodeBody { get; } = Convert(theme.AppSoft);
    public SKColor Text { get; } = Convert(theme.Contrast);
    public SKColor TextSoft { get; } = Convert(theme.ContrastSoft);
    public SKColor GridDot { get; } = Convert(theme.Border);
    public SKColor Selection { get; } = Convert(theme.Accent);
    public SKColor SelectionSoft { get; } = Convert(theme.Accent).WithAlpha(150);

    public SKColor NodeOutline { get; } = Convert(theme.Graph.NodeOutline);
    public SKColor HoveredNodeOutline { get; } = Convert(theme.Graph.HoveredNodeOutline);
    public SKColor HeaderText { get; } = Convert(theme.Graph.HeaderText);
    public SKColor HeaderTextSoft { get; } = Convert(theme.Graph.HeaderTextSoft);
    public SKColor Shadow { get; } = Convert(theme.Graph.Shadow);
    public SKColor Message { get; } = Convert(theme.Graph.Message);
    public SKColor WireUnderlay { get; } = Convert(theme.Graph.WireUnderlay);
    public SKColor SocketOutline { get; } = Convert(theme.Graph.SocketOutline);

    /// <summary>Gets the color of wires and sockets.</summary>
    public SKColor Signal(GraphHue hue) => Signals[(int)hue];

    /// <summary>Gets the color of the header of a node.</summary>
    public SKColor Category(GraphHue hue) => Categories[(int)hue];

    /// <summary>Gets the color of the body of a tinted node.</summary>
    public SKColor BodyTint(GraphHue hue) => BodyTints[(int)hue];

    private static SKColor Convert(Color color) => new(color.R, color.G, color.B, color.A);
}
