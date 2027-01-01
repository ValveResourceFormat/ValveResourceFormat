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

    /// <summary>Largest rounding error of <see cref="WireShape.End"/> when both nodes move together, in units.</summary>
    private const float EndTolerance = 0.05f;

    /// <summary>Shape in units from the start of the wire, which stays the same while both nodes move together.</summary>
    private sealed class WireShape : IDisposable
    {
        /// <summary>End of the wire from the start.</summary>
        public Vector2 End { get; private set; }

        /// <summary>Whether the layout has routed the wire.</summary>
        public bool IsRouted { get; private set; }

        /// <summary>Lines or curves from the start to the end.</summary>
        public SKPath Path { get; private set; } = new();

        /// <summary>Area that the pointer hits, or null before the first use.</summary>
        public SKPath? HitArea { get; set; }

        /// <summary>Gradient between two hues, or null before the first use.</summary>
        public SKShader? Gradient { get; set; }

        /// <summary>Point on the wire below the middle of the label, or null before the first use.</summary>
        public SKPoint? LabelCenter { get; set; }

        /// <summary>Measured label, or null before the first use. Stays when the wire moves.</summary>
        public WireLabel? Label { get; set; }

        /// <summary>Replaces the path with one through the points of a route.</summary>
        public void SetRoute(Vector2 end, SKPath path)
        {
            Clear();
            Path.Dispose();
            Path = path;
            End = end;
            IsRouted = true;
        }

        /// <summary>Changes the path to a plain one. Allocates nothing, because a dragged node does this with each movement.</summary>
        /// <param name="end">End of the wire from the start.</param>
        /// <param name="handle">Length of the level handles at both ends.</param>
        /// <param name="template">Path whose handles end at (1, 0) and (0, 1), and the path itself at (1, 1).</param>
        public void SetPlain(Vector2 end, float handle, SKPath template)
        {
            Clear();
            var matrix = SKMatrix.Identity with { ScaleX = handle, SkewX = end.X - handle, ScaleY = end.Y };
            template.Transform(in matrix, Path);
            End = end;
            IsRouted = false;
        }

        private void Clear()
        {
            HitArea?.Dispose();
            HitArea = null;
            Gradient?.Dispose();
            Gradient = null;
            LabelCenter = null;
        }

        public void Dispose()
        {
            Clear();
            Path.Dispose();
            Label?.Text?.Dispose();
        }
    }

    /// <param name="Text">Text of the label, or null for one without anything to draw.</param>
    /// <param name="BoxSize">Size of the box behind the text.</param>
    private readonly record struct WireLabel(SKTextBlob? Text, SKSize BoxSize);

    private readonly Dictionary<GraphWire, WireShape> Shapes = [];

    private readonly SKPathEffect Dashes = SKPathEffect.CreateDash([10f, 7f], 0f);
    private readonly SKPaint UnderlayPaint = new() { IsAntialias = true, Style = SKPaintStyle.Stroke };
    private readonly SKPaint WirePaint = new() { IsAntialias = true, Style = SKPaintStyle.Stroke };
    private readonly SKPaint LabelPaint = new() { IsAntialias = true };

    /// <summary>Line that reaches 5 units to each side of a wire.</summary>
    private readonly SKPaint HitPaint = new() { Style = SKPaintStyle.Stroke, StrokeWidth = 10f };

    private readonly SKPathMeasure PathMeasure = new();

    /// <summary>Template of a curve for <see cref="WireShape.SetPlain"/>.</summary>
    private readonly SKPath PlainCurve = CreatePlainCurve();

    /// <summary>Template of straight lines for <see cref="WireShape.SetPlain"/>.</summary>
    private readonly SKPath PlainLines = CreatePlainLines();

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
        HitPaint.Dispose();
        PathMeasure.Dispose();
        PlainCurve.Dispose();
        PlainLines.Dispose();
    }

    private static SKPath CreatePlainCurve()
    {
        using var builder = new SKPathBuilder();
        builder.MoveTo(0, 0);
        builder.CubicTo(1, 0, 0, 1, 1, 1);
        return builder.Detach();
    }

    private static SKPath CreatePlainLines()
    {
        using var builder = new SKPathBuilder();
        builder.MoveTo(0, 0);
        builder.LineTo(1, 0);
        builder.LineTo(0, 1);
        builder.LineTo(1, 1);
        return builder.Detach();
    }

    /// <summary>Drops all shapes. Call after a change of routes, because a shape only notices moved ends.</summary>
    public void ClearShapes()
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

    /// <summary>Whether the pointer hits a wire, also in the gaps of a dashed one.</summary>
    /// <param name="wire">Wire to test.</param>
    /// <param name="point">Place of the pointer in units.</param>
    public bool IsAt(GraphWire wire, Vector2 point)
    {
        if (!GetReach(wire).Contains(point.X, point.Y))
        {
            return false;
        }

        var start = Geometry.PivotOf(wire.From);
        var shape = GetShape(wire, start, Geometry.PivotOf(wire.To));
        shape.HitArea ??= HitPaint.GetFillPath(shape.Path);

        return shape.HitArea.Contains(point.X - start.X, point.Y - start.Y);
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
        frame.Canvas.Save();
        frame.Canvas.Translate(from.X, from.Y);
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
                SKPoint.Empty,
                new SKPoint(shape.End.X, shape.End.Y),
                [Palette.Signal(wire.From.Hue), Palette.Signal(wire.To.Hue)],
                SKShaderTileMode.Clamp);

            WirePaint.Color = SKColors.White;
            WirePaint.Shader = shape.Gradient;
        }

        frame.Canvas.DrawPath(shape.Path, WirePaint);

        if (wire.Label != null && frame.Zoom >= SmallestLabelZoom)
        {
            shape.LabelCenter ??= GetLabelCenter(shape.Path);
            shape.Label ??= CreateLabel(wire.Label);
            DrawLabel(frame.Canvas, shape.Label.Value, shape.LabelCenter.Value);
        }

        frame.Canvas.Restore();
    }

    private void DrawLabel(SKCanvas canvas, WireLabel label, SKPoint center)
    {
        var (text, size) = label;
        var box = SKRect.Create(center.X - size.Width / 2f, center.Y - size.Height / 2f, size.Width, size.Height);

        LabelPaint.Color = Palette.Canvas.WithAlpha(215);
        canvas.DrawRoundRect(box, 4f, 4f, LabelPaint);

        if (text != null)
        {
            LabelPaint.Color = Palette.TextSoft;
            canvas.DrawText(text, box.Left + 4f, box.MidY + GraphMetrics.WireLabelFont.BaselineOffset, LabelPaint);
        }
    }

    /// <summary>
    /// Gets the point a quarter of the way along a wire. There, wires that share a socket
    /// have spread apart, and wires in both directions have not crossed yet.
    /// </summary>
    private SKPoint GetLabelCenter(SKPath path)
    {
        PathMeasure.SetPath(path);
        return PathMeasure.GetPosition(PathMeasure.Length / 4f);
    }

    private static WireLabel CreateLabel(string text)
    {
        var font = GraphMetrics.WireLabelFont;
        var metrics = font.Main.Metrics;
        return new WireLabel(font.CreateText(text), new SKSize(font.MeasureText(text) + 8f, metrics.Descent - metrics.Ascent + 4f));
    }

    /// <summary>Gets the shape of a wire, which changes when the distance between the two ends does.</summary>
    private WireShape GetShape(GraphWire wire, Vector2 from, Vector2 to)
    {
        var isLoop = wire.From.Owner == wire.To.Owner;

        // The layout skips a node that has no wire to another one
        if (isLoop && Geometry.TryRouteOf(wire) is not { IsRouted: true })
        {
            document.ReanchorWireWaypoints(wire.From.Owner);
        }

        var waypoints = Geometry.TryRouteOf(wire) is { IsRouted: true } route ? route.Waypoints : null;
        var end = to - from;

        if (!Shapes.TryGetValue(wire, out var shape))
        {
            shape = new WireShape();
            Shapes[wire] = shape;
        }
        else if (shape.IsRouted == (waypoints != null) && Vector2.Distance(shape.End, end) < EndTolerance)
        {
            return shape;
        }

        if (waypoints != null)
        {
            shape.SetRoute(end, CreateRoutedPath(from, waypoints, to, hasCurves: !IsStraight && !isLoop));
        }
        else if (IsStraight)
        {
            shape.SetPlain(end, StraightStub, PlainLines);
        }
        else
        {
            shape.SetPlain(end, GraphWireCurve.HandleOffset(from, to), PlainCurve);
        }

        return shape;
    }

    private static SKPath CreateRoutedPath(Vector2 from, List<Vector2> waypoints, Vector2 to, bool hasCurves)
    {
        using var builder = new SKPathBuilder();
        builder.MoveTo(0, 0);

        if (hasCurves)
        {
            foreach (var (_, control0, control1, end) in GraphWireCurve.Spans(from, waypoints, to))
            {
                builder.CubicTo(ToPathPoint(control0), ToPathPoint(control1), ToPathPoint(end));
            }
        }
        else
        {
            foreach (var waypoint in waypoints)
            {
                builder.LineTo(ToPathPoint(waypoint));
            }

            builder.LineTo(ToPathPoint(to));
        }

        return builder.Detach();

        SKPoint ToPathPoint(Vector2 point) => new(point.X - from.X, point.Y - from.Y);
    }
}
