using SkiaSharp;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.Graphs;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Graphs;

/// <summary>Draws the nodes of a graph with their rows and sockets. Keeps the texts of each node until the content changes.</summary>
/// <param name="geometry">Sizes and rows of the nodes.</param>
/// <param name="palette">Colors at the start.</param>
internal sealed class GraphNodes(GraphGeometry geometry, GraphPalette palette) : IDisposable
{
    /// <summary>Zoom below which a node has only the body, the header and the outline.</summary>
    private const float SmallestDetailZoom = 0.2f;

    /// <summary>Width of the icon of a row in units.</summary>
    private const float IconSize = 14f;

    /// <summary>Distance from the middle of the mark of an annotation to the corners, in units.</summary>
    private const float MarkRadius = 4f;

    private static readonly SKSamplingOptions IconSampling = new(SKFilterMode.Linear, SKMipmapMode.Linear);

    /// <summary>Corner radii of a header, from the upper left corner clockwise.</summary>
    private static readonly SKPoint[] HeaderRadii =
    [
        new(GraphMetrics.CornerRadius, GraphMetrics.CornerRadius),
        new(GraphMetrics.CornerRadius, GraphMetrics.CornerRadius),
        default,
        default,
    ];

    /// <param name="left">Text at the left, or null.</param>
    /// <param name="input">Socket at the left, or null.</param>
    /// <param name="output">Socket at the right, or null.</param>
    private sealed class RowContent(string? left, GraphSocket? input = null, GraphSocket? output = null) : IDisposable
    {
        public SKTextBlob? Left { get; } = GraphMetrics.RowFont.CreateText(left);
        public SKTextBlob? Right { get; } = GraphMetrics.RowFont.CreateText(output?.Name);
        public GraphSocket? Input { get; } = input;
        public GraphSocket? Output { get; } = output;

        public void Dispose()
        {
            Left?.Dispose();
            Right?.Dispose();
        }
    }

    /// <param name="node">Node with the title and subtitle.</param>
    /// <param name="rows">Content of each row.</param>
    private sealed class NodeContent(GraphNode node, RowContent[] rows) : IDisposable
    {
        /// <summary>Value of <see cref="GraphNode.ContentVersion"/> with this content.</summary>
        public int Version { get; } = node.ContentVersion;

        public SKTextBlob? Title { get; } = GraphMetrics.TitleFont.CreateText(node.Title);
        public SKTextBlob? Subtitle { get; } = GraphMetrics.SubtitleFont.CreateText(node.Subtitle);
        public RowContent[] Rows { get; } = rows;

        public void Dispose()
        {
            Title?.Dispose();
            Subtitle?.Dispose();

            foreach (var row in Rows)
            {
                row.Dispose();
            }
        }
    }

    /// <summary>Shadow or glow around a node in the colors of a palette.</summary>
    private sealed class Shadows(GraphPalette palette) : IDisposable
    {
        public SKImageFilter Normal { get; } = SKImageFilter.CreateDropShadow(0, 2f, 8f, 8f, palette.Shadow);
        public SKImageFilter Selected { get; } = SKImageFilter.CreateDropShadow(0, 0, 12f, 12f, palette.Selection.WithAlpha(140));
        public SKImageFilter Connected { get; } = SKImageFilter.CreateDropShadow(0, 0, 10f, 10f, palette.Selection.WithAlpha(80));

        public void Dispose()
        {
            Normal.Dispose();
            Selected.Dispose();
            Connected.Dispose();
        }
    }

    private readonly Dictionary<GraphNode, NodeContent> Contents = [];

    private readonly SKPaint FillPaint = new() { IsAntialias = true };
    private readonly SKPaint LinePaint = new() { IsAntialias = true, Style = SKPaintStyle.Stroke };
    private readonly SKPaint TextPaint = new() { IsAntialias = true };
    private readonly SKRoundRect Header = new();
    private readonly SKPath Mark = CreateMark();
    private Shadows NodeShadows = new(palette);

    /// <summary>Function that returns the picture for a <see cref="GraphNode.IconKey"/>, or null for none.</summary>
    public Func<string, SKImage?>? IconResolver { get; set; }

    public GraphPalette Palette
    {
        get;
        set
        {
            field = value;
            NodeShadows.Dispose();
            NodeShadows = new Shadows(value);
        }
    } = palette;

    /// <summary>Creates a diamond around the origin.</summary>
    private static SKPath CreateMark()
    {
        using var builder = new SKPathBuilder();
        builder.MoveTo(0, -MarkRadius);
        builder.LineTo(MarkRadius, 0);
        builder.LineTo(0, MarkRadius);
        builder.LineTo(-MarkRadius, 0);
        builder.Close();
        return builder.Detach();
    }

    public void Dispose()
    {
        foreach (var content in Contents.Values)
        {
            content.Dispose();
        }

        NodeShadows.Dispose();
        FillPaint.Dispose();
        LinePaint.Dispose();
        TextPaint.Dispose();
        Header.Dispose();
        Mark.Dispose();
    }

    public void Draw(in GraphFrame frame, GraphNode node, SKRect place, NodeLook look)
    {
        var canvas = frame.Canvas;
        var hasDetails = frame.Zoom >= SmallestDetailZoom;

        if (hasDetails)
        {
            FillPaint.ImageFilter = GetShadow(look);
        }

        FillPaint.Color = node.BodyTint is { } tint ? Palette.BodyTint(tint) : Palette.NodeBody;
        canvas.DrawRoundRect(place, GraphMetrics.CornerRadius, GraphMetrics.CornerRadius, FillPaint);
        FillPaint.ImageFilter = null;

        Header.SetRectRadii(SKRect.Create(place.Left, place.Top, place.Width, GraphMetrics.HeaderHeight), HeaderRadii);
        FillPaint.Color = Palette.Category(node.EffectiveCategory);
        canvas.DrawRoundRect(Header, FillPaint);

        if (hasDetails && node.IconKey != null && IconResolver?.Invoke(node.IconKey) is { } icon)
        {
            var iconSize = GraphMetrics.HeaderHeight - 4f;
            canvas.DrawImage(icon, SKRect.Create(place.Left + 4f, place.Top + 2f, iconSize, iconSize), IconSampling);
        }

        (LinePaint.Color, LinePaint.StrokeWidth) = GetOutline(look);
        canvas.DrawRoundRect(place, GraphMetrics.CornerRadius, GraphMetrics.CornerRadius, LinePaint);

        var measured = geometry.NodeOf(node);
        var content = GetContent(node, measured.LayoutRows);
        DrawTitle(canvas, node, place, content, measured.SubtitleWidth);

        if (!hasDetails)
        {
            return;
        }

        for (var i = 0; i < content.Rows.Length; i++)
        {
            DrawRow(canvas, measured.LayoutRows[i], content.Rows[i], place, place.Top + measured.RowCenters[i], measured.OutputNameWidths[i]);
        }
    }

    private SKImageFilter GetShadow(NodeLook look) => look switch
    {
        NodeLook.Normal or NodeLook.Hovered => NodeShadows.Normal,
        NodeLook.Selected => NodeShadows.Selected,
        _ => NodeShadows.Connected,
    };

    private (SKColor Color, float Width) GetOutline(NodeLook look) => look switch
    {
        NodeLook.Selected => (Palette.Selection, 2f),
        NodeLook.Input => (Palette.Signal(GraphHue.Cyan), 1.6f),
        NodeLook.Output => (Palette.Signal(GraphHue.Orange), 1.6f),
        NodeLook.Connected => (Palette.SelectionSoft, 1.6f),
        NodeLook.Hovered => (Palette.HoveredNodeOutline, 1.4f),
        _ => (Palette.NodeOutline, 1f),
    };

    private void DrawTitle(SKCanvas canvas, GraphNode node, SKRect place, NodeContent content, float subtitleWidth)
    {
        // Measure adds this width for any IconKey
        var iconWidth = node.IconKey != null ? GraphMetrics.HeaderHeight : 0f;
        var baseline = place.Top + GraphMetrics.HeaderHeight / 2f + GraphMetrics.TitleFont.BaselineOffset;

        DrawText(canvas, content.Title, place.Left + iconWidth + GraphMetrics.MarginX, baseline, Palette.HeaderText);
        DrawText(canvas, content.Subtitle, place.Right - GraphMetrics.MarginX - subtitleWidth, baseline, Palette.HeaderTextSoft);
    }

    private void DrawRow(SKCanvas canvas, GraphRow row, RowContent content, SKRect place, float centerY, float outputNameWidth)
    {
        var left = place.Left + GraphMetrics.MarginX;
        var baseline = centerY + GraphMetrics.RowFont.BaselineOffset;

        switch (row)
        {
            case TextRow { IsMessage: true }:
                DrawIcon(canvas, AppIcons.Icons["About"], left, centerY);
                DrawText(canvas, content.Left, left + GraphMetrics.IconColumn, baseline, Palette.Message);
                break;

            case ResourceRow resource:
                DrawIcon(canvas, AppIcons.ForExtension(resource.Icon), left, centerY);
                DrawText(canvas, content.Left, left + GraphMetrics.IconColumn, baseline, Palette.Signal(resource.Hue));
                break;

            case AnnotationRow annotation:
                DrawMark(canvas, left + MarkRadius, centerY, Palette.Signal(annotation.Hue));
                DrawText(canvas, content.Left, left + GraphMetrics.MarkColumn, baseline, Palette.Signal(annotation.Hue));
                break;

            default:
                if (content.Input != null)
                {
                    DrawSocket(canvas, content.Input, place.Left, centerY);
                }

                if (content.Output != null)
                {
                    DrawSocket(canvas, content.Output, place.Right, centerY);
                }

                DrawText(canvas, content.Left, left, baseline, Palette.Text);
                DrawText(canvas, content.Right, place.Right - GraphMetrics.MarginX - outputNameWidth, baseline, Palette.Text);
                break;
        }
    }

    private void DrawText(SKCanvas canvas, SKTextBlob? text, float x, float baseline, SKColor color)
    {
        if (text != null)
        {
            TextPaint.Color = color;
            canvas.DrawText(text, x, baseline, TextPaint);
        }
    }

    private void DrawIcon(SKCanvas canvas, Icon icon, float x, float centerY)
    {
        if (icon.GetDrawing(Palette.Theme) is not { } drawing)
        {
            return;
        }

        canvas.Save();
        canvas.Translate(x, centerY - IconSize / 2f);
        canvas.Scale(IconSize / drawing.CullRect.Width);
        canvas.DrawPicture(drawing);
        canvas.Restore();
    }

    private void DrawMark(SKCanvas canvas, float x, float y, SKColor color)
    {
        canvas.Save();
        canvas.Translate(x, y);
        FillPaint.Color = color;
        canvas.DrawPath(Mark, FillPaint);
        canvas.Restore();
    }

    private void DrawSocket(SKCanvas canvas, GraphSocket socket, float x, float y)
    {
        var color = Palette.Signal(socket.Hue);

        if (!socket.IsConnected)
        {
            const float LineWidth = 1.8f;

            LinePaint.Color = color;
            LinePaint.StrokeWidth = LineWidth;
            canvas.DrawCircle(x, y, GraphMetrics.SocketRadius - LineWidth / 2f, LinePaint);
            return;
        }

        FillPaint.Color = color;
        LinePaint.Color = Palette.SocketOutline;
        LinePaint.StrokeWidth = 1f;

        if (socket.IsInput && socket.Wires.Count > 1)
        {
            const float Radius = 4.5f;
            var capsule = new SKRect(x - Radius, y - 8f, x + Radius, y + 8f);

            canvas.DrawRoundRect(capsule, Radius, Radius, FillPaint);
            canvas.DrawRoundRect(capsule, Radius, Radius, LinePaint);
            return;
        }

        canvas.DrawCircle(x, y, GraphMetrics.SocketRadius, FillPaint);
        canvas.DrawCircle(x, y, GraphMetrics.SocketRadius, LinePaint);
    }

    private NodeContent GetContent(GraphNode node, List<GraphRow> layoutRows)
    {
        if (Contents.TryGetValue(node, out var content))
        {
            if (content.Version == node.ContentVersion)
            {
                return content;
            }

            content.Dispose();
        }

        var rows = new RowContent[layoutRows.Count];

        for (var i = 0; i < rows.Length; i++)
        {
            rows[i] = CreateRow(layoutRows[i]);
        }

        content = new NodeContent(node, rows);
        Contents[node] = content;
        return content;
    }

    private static RowContent CreateRow(GraphRow row) => row switch
    {
        TextRow text => new(text.Text),
        ResourceRow resource => new(resource.Text),
        AnnotationRow annotation => new(annotation.Text),
        SocketRow { Socket: { IsInput: true } input } => new(input.Name, input),
        SocketRow { Socket: var output } => new(null, output: output),
        PairedSocketRow pair => new(pair.Input?.Name, pair.Input, pair.Output),
    };
}
