using System.Drawing;
using System.Runtime.InteropServices;
using Source2Viewer.UI.Core;

namespace Source2Viewer.UI.Drawing;

/// <summary>Content of a window as plain data in drawing order. Can be drawn several times.</summary>
public sealed class DrawList
{
    private readonly List<DrawRect> rects = [];
    private readonly List<DrawBatch> batches = [];
    private readonly List<ViewportPlace> viewports = [];

    /// <summary>Size of the window in pixels, or empty before the first build.</summary>
    public Size Size { get; private set; }

    public ReadOnlySpan<DrawRect> Rects => CollectionsMarshal.AsSpan(rects);

    public ReadOnlySpan<DrawBatch> Batches => CollectionsMarshal.AsSpan(batches);

    public ReadOnlySpan<ViewportPlace> Viewports => CollectionsMarshal.AsSpan(viewports);

    internal void Begin(Size size)
    {
        Size = size;
        rects.Clear();
        batches.Clear();
        viewports.Clear();
    }

    /// <summary>Adds a rectangle. Starts a new batch when the last one has the picture of another viewport.</summary>
    /// <param name="rect">Rectangle to add.</param>
    /// <param name="viewport">Owner of the picture in the rectangle, or null for none.</param>
    internal void Add(in DrawRect rect, IViewport? viewport = null)
    {
        rects.Add(rect);

        if (batches.Count > 0)
        {
            var last = batches[^1];

            if (viewport == null || last.Viewport == null || last.Viewport == viewport)
            {
                batches[^1] = new DrawBatch(last.First, last.Count + 1, last.Viewport ?? viewport);
                return;
            }
        }

        batches.Add(new DrawBatch(rects.Count - 1, 1, viewport));
    }

    internal void AddViewport(IViewport viewport, Rectangle place) => viewports.Add(new ViewportPlace(viewport, place, viewport.PictureSize));
}
