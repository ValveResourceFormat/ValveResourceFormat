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

    /// <summary>Title bar of the window, whose values change with each build.</summary>
    public TitleBar TitleBar { get; } = new();

    public ReadOnlySpan<DrawRect> Rects => CollectionsMarshal.AsSpan(AllRects);

    public ReadOnlySpan<DrawBatch> Batches => CollectionsMarshal.AsSpan(AllBatches);

    public ReadOnlySpan<ViewportPlace> Viewports => CollectionsMarshal.AsSpan(AllViewports);

    internal void Begin(Size size)
    {
        Size = size;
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

    /// <summary>Scales the last rectangles as one picture. Call once for each of them, and not for pictures of viewports.</summary>
    /// <param name="first">Index of the first rectangle to scale.</param>
    /// <param name="origin">Point that stays in place.</param>
    /// <param name="scale">Factor for all sizes.</param>
    internal void Scale(int first, Point origin, float scale)
    {
        var originEdges = new Vector4(origin.X, origin.Y, origin.X, origin.Y);

        foreach (ref var rect in CollectionsMarshal.AsSpan(AllRects)[first..])
        {
            var place = rect.Place;

            rect = rect with
            {
                Place = Vector4.Lerp(originEdges, place, scale),
                Clip = Vector4.Lerp(originEdges, rect.Clip, scale),
                Radii = rect.Radii * scale,
                LineWidth = rect.LineWidth * scale,
                FadeWidth = rect.FadeWidth * scale,
                TextureSize = new Vector2(place.Z - place.X, place.W - place.Y),
            };
        }
    }

    /// <summary>Finds the place of a viewport in pixels of the window, or returns null for a hidden one.</summary>
    public Rectangle? FindPlace(IViewport viewport)
    {
        foreach (var place in Viewports)
        {
            if (place.Viewport == viewport)
            {
                return place.Place;
            }
        }

        return null;
    }

    internal void AddViewport(IViewport viewport, Rectangle place) => AllViewports.Add(new ViewportPlace(viewport, place, viewport.PictureSize));
}
