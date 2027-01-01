using SkiaSharp;
using ValveResourceFormat.Graphs;

namespace ValveResourceFormat.App.Graphs;

/// <summary>Draws the wires of a graph with their labels. Keeps the shape of each wire until one of the ends moves.</summary>
internal sealed class GraphWires(GraphDocument document, GraphPalette palette) : IDisposable
{
    /// <summary>Zoom below which wires have no labels.</summary>
    private const float SmallestLabelZoom = 0.4f;

    /// <summary>Factor of the width for a wire that is selected or under the pointer.</summary>
    private const float WideFactor = 1.8f;

    /// <summary>Additional width of the line below a wire, in units.</summary>
    private const float UnderlayWidth = 1.6f;

    /// <summary>Level piece at both ends of a straight wire, in units.</summary>
    private const float StraightStub = 14f;

    private sealed class WireShape(Vector2 from, Vector2 to, SKPath path) : IDisposable
    {
        public Vector2 From { get; } = from;
        public Vector2 To { get; } = to;
        public SKPath Path { get; } = path;

        /// <summary>Gradient between two hues, or null before the first use.</summary>
        public SKShader? Gradient { get; set; }

        /// <summary>Text of the label, or null before the first use.</summary>
        public SKTextBlob? Label { get; set; }

        /// <summary>Box behind the label.</summary>
        public SKRect LabelBox { get; set; }

        public void Dispose()
        {
            Path.Dispose();
            Gradient?.Dispose();
            Label?.Dispose();
        }
    }

    private readonly Dictionary<GraphWire, WireShape> Shapes = [];

    private readonly SKPathEffect Dashes = SKPathEffect.CreateDash([10f, 7f], 0f);
    private readonly SKPaint UnderlayPaint = new() { IsAntialias = true, Style = SKPaintStyle.Stroke };
    private readonly SKPaint WirePaint = new() { IsAntialias = true, Style = SKPaintStyle.Stroke };
    private readonly SKPaint LabelPaint = new() { IsAntialias = true };

    private GraphGeometry Geometry => document.Geometry;

    public GraphPalette Palette
    {
        get;
        set
        {
            field = value;

            // Gradients contain colors of the palette
            ClearShapes();
        }
    } = palette;

    /// <summary>Whether wires are straight lines with corners in place of curves.</summary>
    public bool IsStraight
    {
        get;
        set
        {
            if (field != value)
            {
                field = value;
                ClearShapes();
            }
        }
    }

    public void Dispose()
    {
        ClearShapes();
        Dashes.Dispose();
        UnderlayPaint.Dispose();
        WirePaint.Dispose();
        LabelPaint.Dispose();
    }

    private void ClearShapes()
    {
        foreach (var shape in Shapes.Values)
        {
            shape.Dispose();
        }

        Shapes.Clear();
    }

    /// <summary>Gets an area that contains the drawn wire, without building the shape.</summary>
    public SKRect GetReach(GraphWire wire)
    {
        var from = Geometry.PivotOf(wire.From);
        var to = Geometry.PivotOf(wire.To);

        // A wire that goes backwards has handles of up to 250 units
        var reach = new SKRect(
            Math.Min(from.X, to.X) - 260f,
            Math.Min(from.Y, to.Y) - 10f,
            Math.Max(from.X, to.X) + 260f,
            Math.Max(from.Y, to.Y) + 10f);

        if (Geometry.TryRouteOf(wire) is { IsRouted: true } route)
        {
            foreach (var waypoint in route.Waypoints)
            {
                reach.Union(new SKRect(waypoint.X - 40f, waypoint.Y - 40f, waypoint.X + 40f, waypoint.Y + 40f));
            }
        }

        return reach;
    }

    /// <summary>Draws a wire, unless both ends are at the same place.</summary>
    /// <param name="frame">Picture to draw into.</param>
    /// <param name="wire">Wire to draw.</param>
    /// <param name="isWide">Whether the wire is selected or under the pointer.</param>
    /// <param name="hasSelectionColor">Whether the wire has the color of the selection.</param>
    public void Draw(in GraphFrame frame, GraphWire wire, bool isWide, bool hasSelectionColor)
    {
        var from = Geometry.PivotOf(wire.From);
        var to = Geometry.PivotOf(wire.To);

        if (Vector2.Distance(from, to) < 1f)
        {
            return;
        }

        var shape = GetShape(wire, from, to);

        // Keep WireWidth in pixels when zoomed out
        var width = GraphMetrics.WireWidth * Math.Max(1f, 1f / frame.PixelsPerUnit);

        if (isWide)
        {
            width *= WideFactor;
        }

        UnderlayPaint.Color = Palette.WireUnderlay;
        UnderlayPaint.StrokeWidth = width + UnderlayWidth;
        frame.Canvas.DrawPath(shape.Path, UnderlayPaint);

        WirePaint.StrokeWidth = width;
        WirePaint.PathEffect = wire.Dashed ? Dashes : null;
        WirePaint.Shader = null;

        if (hasSelectionColor)
        {
            WirePaint.Color = Palette.Selection;
        }
        else if (wire.From.Hue == wire.To.Hue)
        {
            WirePaint.Color = Palette.Signal(wire.From.Hue);
        }
        else
        {
            shape.Gradient ??= SKShader.CreateLinearGradient(
                new SKPoint(from.X, from.Y),
                new SKPoint(to.X, to.Y),
                [Palette.Signal(wire.From.Hue), Palette.Signal(wire.To.Hue)],
                SKShaderTileMode.Clamp);

            WirePaint.Color = SKColors.White;
            WirePaint.Shader = shape.Gradient;
        }

        frame.Canvas.DrawPath(shape.Path, WirePaint);

        if (wire.Label != null && frame.Zoom >= SmallestLabelZoom)
        {
            DrawLabel(frame.Canvas, wire.Label, shape);
        }
    }

    private void DrawLabel(SKCanvas canvas, string label, WireShape shape)
    {
        var font = GraphMetrics.WireLabelFont;

        if (shape.Label == null)
        {
            shape.Label = font.CreateText(label);
            shape.LabelBox = GetLabelBox(shape.Path, font, label);
        }

        LabelPaint.Color = Palette.Canvas.WithAlpha(215);
        canvas.DrawRoundRect(shape.LabelBox, 4f, 4f, LabelPaint);

        if (shape.Label != null)
        {
            LabelPaint.Color = Palette.TextSoft;
            canvas.DrawText(shape.Label, shape.LabelBox.Left + 4f, shape.LabelBox.MidY + font.BaselineOffset, LabelPaint);
        }
    }

    /// <summary>
    /// Gets the box around a label a quarter of the way along the wire. There, wires that share a socket
    /// have spread apart, and wires in both directions have not crossed yet.
    /// </summary>
    private static SKRect GetLabelBox(SKPath path, GraphFont font, string label)
    {
        using var measure = new SKPathMeasure(path);
        var middle = measure.GetPosition(measure.Length / 4f);

        var metrics = font.Main.Metrics;
        var size = new SKSize(font.MeasureText(label) + 8f, metrics.Descent - metrics.Ascent + 4f);

        return SKRect.Create(middle.X - size.Width / 2f, middle.Y - size.Height / 2f, size.Width, size.Height);
    }

    private WireShape GetShape(GraphWire wire, Vector2 from, Vector2 to)
    {
        if (Shapes.TryGetValue(wire, out var shape))
        {
            if (shape.From == from && shape.To == to)
            {
                return shape;
            }

            shape.Dispose();
        }

        var isLoop = wire.From.Owner == wire.To.Owner;

        // The layout skips a node that has no wire to another one
        if (isLoop && Geometry.TryRouteOf(wire) is not { IsRouted: true })
        {
            document.ReanchorWireWaypoints(wire.From.Owner);
        }

        using var builder = new SKPathBuilder();
        builder.MoveTo(from.X, from.Y);

        var waypoints = Geometry.TryRouteOf(wire) is { IsRouted: true } route ? route.Waypoints : null;

        if (IsStraight || isLoop)
        {
            AddLines(builder, from, waypoints, to);
        }
        else
        {
            AddCurves(builder, from, waypoints, to);
        }

        shape = new WireShape(from, to, builder.Detach());
        Shapes[wire] = shape;
        return shape;
    }

    private static void AddLines(SKPathBuilder builder, Vector2 from, List<Vector2>? waypoints, Vector2 to)
    {
        // The level ends show to which socket the wire belongs
        waypoints ??= [new(from.X + StraightStub, from.Y), new(to.X - StraightStub, to.Y)];

        foreach (var waypoint in waypoints)
        {
            builder.LineTo(waypoint.X, waypoint.Y);
        }

        builder.LineTo(to.X, to.Y);
    }

    private static void AddCurves(SKPathBuilder builder, Vector2 from, List<Vector2>? waypoints, Vector2 to)
    {
        foreach (var (_, control0, control1, end) in GraphWireCurve.Spans(from, waypoints, to))
        {
            builder.CubicTo(control0.X, control0.Y, control1.X, control1.Y, end.X, end.Y);
        }
    }
}
