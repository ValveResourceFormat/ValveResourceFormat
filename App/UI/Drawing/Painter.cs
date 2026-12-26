using System.Drawing;
using Source2Viewer.UI.Core;

namespace Source2Viewer.UI.Drawing;

/// <summary>What controls draw with after the layout. Places are in pixels of the window, and all other sizes at 100% scale.</summary>
internal sealed class Painter(DrawList drawList)
{
    private Scale Scale;
    private Rectangle Clip;

    /// <summary>Begins an empty picture of the window.</summary>
    public void Begin(Size window, Scale scale)
    {
        drawList.Begin(window);
        Scale = scale;
        Clip = new Rectangle(Point.Empty, window);
    }

    /// <summary>Draws a control, unless nothing of it can be seen.</summary>
    public void Draw(Control control)
    {
        Clip = control.Clip;

        if (IsVisible(control.Place))
        {
            control.Draw(this);
        }
    }

    /// <summary>Fills a rectangle.</summary>
    /// <param name="place">Place of the rectangle in the window.</param>
    /// <param name="color">Color of the whole rectangle.</param>
    /// <param name="radius">Radius of all four corners.</param>
    public void Box(Rectangle place, Color color, int radius = 0) => Add(place, color, radius, lineWidth: 0);

    /// <summary>Draws a line along the inside of the edges of a rectangle.</summary>
    /// <param name="place">Place of the rectangle in the window, line included.</param>
    /// <param name="color">Color of the line.</param>
    /// <param name="width">Width of the line.</param>
    /// <param name="radius">Radius of all four corners.</param>
    public void Border(Rectangle place, Color color, int width = 1, int radius = 0) => Add(place, color, radius, width);

    /// <summary>
    /// Draws the picture of a viewport into the upper left corner of its place, without stretching it. A picture of
    /// another size is cut or leaves the rest free.
    /// </summary>
    public void Picture(Rectangle place, IViewport viewport)
    {
        drawList.AddViewport(viewport, place);

        // Without a picture this is empty, so nothing of it is visible
        var size = viewport.PictureSize;
        var shown = place with { Width = Math.Min(size.Width, place.Width), Height = Math.Min(size.Height, place.Height) };

        if (IsVisible(shown))
        {
            var white = ToPremultiplied(Color.White);

            drawList.Add(new DrawRect
            {
                Place = ToEdges(shown),
                Clip = ToEdges(Clip),
                TopLeftColor = white,
                TopRightColor = white,
                BottomLeftColor = white,
                BottomRightColor = white,
                Texture = TextureKind.Picture,
            }, viewport);
        }
    }

    private void Add(Rectangle place, Color color, int radius, int lineWidth)
    {
        if (!IsVisible(place))
        {
            return;
        }

        var premultiplied = ToPremultiplied(color);

        // A larger radius would make the corners overlap, and a small box would vanish
        var largestRadius = Math.Min(place.Width, place.Height) / 2f;

        drawList.Add(new DrawRect
        {
            Place = ToEdges(place),
            Clip = ToEdges(Clip),
            TopLeftColor = premultiplied,
            TopRightColor = premultiplied,
            BottomLeftColor = premultiplied,
            BottomRightColor = premultiplied,
            Radii = new Vector4(Math.Min(Scale.ToPixels(radius), largestRadius)),
            LineWidth = Scale.ToPixels(lineWidth),
        });
    }

    private bool IsVisible(Rectangle place)
    {
        var visible = Rectangle.Intersect(place, Clip);
        return visible.Width > 0 && visible.Height > 0;
    }

    private static Vector4 ToEdges(Rectangle rectangle) => new(rectangle.Left, rectangle.Top, rectangle.Right, rectangle.Bottom);

    /// <summary>Multiplies a color with its alpha, and packs it with red in the lowest byte.</summary>
    private static uint ToPremultiplied(Color color)
    {
        var alpha = color.A;

        return Multiply(color.R) | Multiply(color.G) << 8 | Multiply(color.B) << 16 | (uint)alpha << 24;

        uint Multiply(byte channel) => (uint)((channel * alpha + 127) / 255);
    }
}
