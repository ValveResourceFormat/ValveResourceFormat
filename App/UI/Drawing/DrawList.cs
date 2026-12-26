using System.Drawing;
using System.Runtime.InteropServices;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.UI.Drawing;

/// <summary>Content of a window as plain data in drawing order. Can be drawn several times.</summary>
public sealed class DrawList
{
    private readonly List<DrawRect> AllRects = [];
    private readonly List<DrawBatch> AllBatches = [];
    private readonly List<ViewportPlace> AllViewports = [];

    /// <summary>Size of the window in pixels, or empty before the first build.</summary>
    public Size Size { get; private set; }

    /// <summary>Places in the title bar, or empty without one.</summary>
    public TitleBar TitleBar { get; internal set; }

    public ReadOnlySpan<DrawRect> Rects => CollectionsMarshal.AsSpan(AllRects);

    public ReadOnlySpan<DrawBatch> Batches => CollectionsMarshal.AsSpan(AllBatches);

    public ReadOnlySpan<ViewportPlace> Viewports => CollectionsMarshal.AsSpan(AllViewports);

    internal void Begin(Size size)
    {
        Size = size;
        TitleBar = default;
        AllRects.Clear();
        AllBatches.Clear();
        AllViewports.Clear();
    }

    /// <summary>Adds a rectangle. Starts a new batch when the last one has the picture of another viewport.</summary>
    /// <param name="rect">Rectangle to add.</param>
    /// <param name="viewport">Owner of the picture in the rectangle, or null for none.</param>
    internal void Add(in DrawRect rect, IViewport? viewport = null)
    {
        AllRects.Add(rect);

        if (AllBatches.Count > 0)
        {
            var last = AllBatches[^1];

            if (viewport == null || last.Viewport == null || last.Viewport == viewport)
            {
                AllBatches[^1] = new DrawBatch(last.First, last.Count + 1, last.Viewport ?? viewport);
                return;
            }
        }

        AllBatches.Add(new DrawBatch(AllRects.Count - 1, 1, viewport));
    }

    internal void AddViewport(IViewport viewport, Rectangle place) => AllViewports.Add(new ViewportPlace(viewport, place, viewport.PictureSize));
}
