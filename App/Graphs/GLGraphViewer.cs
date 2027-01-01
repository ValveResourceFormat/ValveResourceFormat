using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using SkiaSharp;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Viewers;
using ValveResourceFormat.Graphs;
using ValveResourceFormat.Renderer;

namespace ValveResourceFormat.App.Graphs;

/// <summary>Viewer for a graph, which Skia draws into the picture. Only the viewer thread uses the graph.</summary>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "Disposed in DisposeGraphics")]
internal abstract class GLGraphViewer : GLFlatViewer
{
    private const float LargestZoom = 2f;

    /// <summary>Part of the view that the graph fills at the start, in the direction that fits tighter.</summary>
    private const float FittedPart = 0.9f;

    /// <summary>Part of the view that the graph fills at the smallest zoom, in the direction that fits tighter.</summary>
    private const float SmallestPart = 0.3f;

    /// <summary>Distance in pixels around the view in which nodes and wires are drawn too.</summary>
    private const float HiddenMargin = 50f;

    private readonly GraphDocument Document = new();
    private readonly SkiaSurface Surface;
    private GraphCanvas? Canvas;

    /// <summary>Area of the graph in units that the user can see.</summary>
    private SKRect Bounds;

    /// <summary>Scale of the display that the size of the content in <see cref="PanZoom"/> has.</summary>
    private float ContentScale = 1f;

    /// <summary>Whether the graph has no nodes, or only hidden ones.</summary>
    public ViewerValue<bool> HasNothingToShow { get; }

    protected GLGraphViewer(ViewerSetup setup) : base(setup)
    {
        Surface = new SkiaSurface(setup.Platform);
        HasNothingToShow = Value(() => Canvas is { HasVisibleNodes: false });
    }

    /// <summary>Adds the nodes and wires, and lays them out.</summary>
    /// <param name="document">Empty graph to fill.</param>
    /// <param name="cancellationToken">Token that ends the layout when the viewer closes.</param>
    protected abstract void BuildGraph(GraphDocument document, CancellationToken cancellationToken);

    protected override void Load()
    {
        base.Load();

        BuildGraph(Document, Queue.ClosingToken);
        Canvas = new GraphCanvas(Document, new GraphPalette(Theme));
        Bounds = Canvas.GetBounds();
    }

    protected override void DisposeGraphics()
    {
        Canvas?.Dispose();
        Surface.Dispose();
        base.DisposeGraphics();
    }

    protected override void OnResize(int w, int h)
    {
        var displayScale = DisplayScale;
        PanZoom.Scale(displayScale / ContentScale);
        ContentScale = displayScale;

        var size = new Vector2(Bounds.Width, Bounds.Height) * displayScale;
        var fittingZoom = Math.Min(w / size.X, h / size.Y);

        PanZoom.SetContent(size, Math.Min(1f, SmallestPart * fittingZoom), LargestZoom);
        PanZoom.Resize(new Vector2(w, h));

        if (DrawnSize.IsEmpty)
        {
            PanZoom.ShowAll(Math.Min(FittedPart * fittingZoom, LargestZoom));
        }
    }

    protected override void TrimRenderTargets()
    {
        base.TrimRenderTargets();
        Surface.Trim();
    }

    protected override void OnPaint(float frameTime, Framebuffer target)
    {
        Debug.Assert(Canvas != null);

        if (Canvas.Palette.Theme != Theme)
        {
            Canvas.Palette = new GraphPalette(Theme);
        }

        var (zoom, position) = PanZoom.Shown;
        var pixelsPerUnit = zoom * ContentScale;

        var canvas = Surface.Begin(target);
        canvas.Save();
        canvas.Translate(-position.X, -position.Y);
        canvas.Scale(pixelsPerUnit);
        canvas.Translate(-Bounds.Left, -Bounds.Top);

        var visible = canvas.LocalClipBounds;
        visible.Inflate(HiddenMargin / pixelsPerUnit, HiddenMargin / pixelsPerUnit);

        Canvas.Draw(new GraphFrame(canvas, visible, zoom, pixelsPerUnit));

        canvas.Restore();
        Surface.End(GraphicsContext.RenderState);
        target.Bind(OpenTK.Graphics.OpenGL.FramebufferTarget.Framebuffer);
    }
}
