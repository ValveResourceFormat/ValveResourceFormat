using System.Drawing;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Drawing;

/// <summary>Drawing functions for controls. Places and font sizes are in pixels of the window, and all other sizes at 100% scale.</summary>
internal sealed class Painter(DrawList drawList, Fonts fonts)
{
    private Scale Scale;
    private Rectangle Clip;

    /// <summary>Outlines of the controls with the focus, which <see cref="EndLayer"/> draws over all controls of the layer.</summary>
    private readonly List<DrawRect> FocusOutlines = [];

    /// <summary>Whether an icon of the current build is still rasterized in the background.</summary>
    public bool LacksIcons { get; private set; }

    /// <inheritdoc cref="DrawList.TitleBar"/>
    public TitleBar TitleBar
    {
        get => drawList.TitleBar;
        set => drawList.TitleBar = value;
    }

    /// <summary>Width of a thin line in pixels, which is 1 at 100% scale.</summary>
    public int LineWidth => Scale.ToPixels(1);

    /// <summary>Clears the draw list for a new build.</summary>
    public void Begin(Size window, Scale scale)
    {
        drawList.Begin(window);
        Scale = scale;
        Clip = new Rectangle(Point.Empty, window);
        LacksIcons = false;
    }

    /// <summary>Draws what lies over all controls of a layer. Call after the last one.</summary>
    public void EndLayer()
    {
        foreach (var outline in FocusOutlines)
        {
            drawList.Add(outline);
        }

        FocusOutlines.Clear();
    }

    /// <summary>Draws a control, unless the control is fully clipped.</summary>
    public void Draw(Control control)
    {
        Clip = control.Clip;

        if (!IsVisible(control.Place))
        {
            return;
        }

        try
        {
            control.Draw(this);
        }
        catch (Exception e) when (control.Page!.TryHandle(e))
        {
            // The window is built again without the control
        }
    }

    /// <summary>Clips the rest of the current control to a rectangle.</summary>
    public void ClipTo(Rectangle place) => Clip.Intersect(place);

    /// <summary>Replaces the clip rectangle for the rest of the current control.</summary>
    public void ReplaceClip(Rectangle place) => Clip = place;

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

    /// <summary>Draws the soft shadow of a popup, a little below the place.</summary>
    /// <param name="place">Place of the popup in the window.</param>
    /// <param name="radius">Radius of all four corners.</param>
    public void Shadow(Rectangle place, int radius)
    {
        var width = Scale.ToPixels(Theme.ShadowWidth);
        var shadow = Rectangle.Inflate(place, width, width);
        shadow.Offset(0, Scale.ToPixels(Theme.ShadowOffset));

        drawList.Add(CreateRect(shadow, Theme.Shadow) with
        {
            Radii = new Vector4(Scale.ToPixels(radius) + width),
            FadeWidth = width * 2,
        });
    }

    /// <summary>Fills the shape of a selected tab, whose lower corners curve outwards beside the place.</summary>
    /// <param name="place">Place of the tab in the window.</param>
    /// <param name="color">Color of the shape.</param>
    /// <param name="radius">Radius of all four corners.</param>
    public void TabShape(Rectangle place, Color color, int radius)
    {
        var corner = Scale.ToPixels(radius);

        if (IsVisible(place))
        {
            drawList.Add(CreateRect(place, color) with { Radii = new Vector4(corner, corner, 0, 0) });
        }

        AddOutwardCorners(place, color, corner, lineWidth: corner);
    }

    /// <summary>Draws a thin line along the inside of a <see cref="TabShape"/>.</summary>
    /// <inheritdoc cref="TabShape"/>
    public void TabBorder(Rectangle place, Color color, int radius)
    {
        var corner = Scale.ToPixels(radius);
        var aboveCorners = Rectangle.FromLTRB(place.Left, place.Top, place.Right, place.Bottom - corner);

        // The line at the lower edge of this rectangle is clipped
        AddClipped(CreateRect(place, color) with { Radii = new Vector4(corner, corner, 0, 0), LineWidth = LineWidth }, aboveCorners);
        AddOutwardCorners(place, color, corner, LineWidth);
        Box(Rectangle.FromLTRB(place.Left - corner / 2, place.Bottom - LineWidth, place.Right + corner / 2, place.Bottom), color);
    }

    /// <summary>Draws the lower corners of a <see cref="TabShape"/>. Each corner is a quarter of a ring.</summary>
    /// <param name="place">Place of the tab in the window.</param>
    /// <param name="color">Color of the ring.</param>
    /// <param name="corner">Inner radius of the ring in pixels.</param>
    /// <param name="lineWidth">Width of the ring in pixels.</param>
    private void AddOutwardCorners(Rectangle place, Color color, int corner, int lineWidth)
    {
        // Each part reaches into the tab by the width of the ring
        var top = place.Bottom - corner;
        var width = corner + lineWidth;

        AddRing(new Point(place.Left - corner, top), new Rectangle(place.Left - corner, top, width, corner));
        AddRing(new Point(place.Right + corner, top), new Rectangle(place.Right - lineWidth, top, width, corner));

        void AddRing(Point center, Rectangle part)
        {
            var ring = new Rectangle(center.X - width, center.Y - width, width * 2, width * 2);
            AddClipped(CreateRect(ring, color) with { Radii = new Vector4(width), LineWidth = lineWidth }, part);
        }
    }

    /// <summary>Adds a rectangle that only shows inside of <paramref name="part"/>.</summary>
    private void AddClipped(in DrawRect rect, Rectangle part)
    {
        if (IsVisible(part))
        {
            drawList.Add(rect with { Clip = ToEdges(Rectangle.Intersect(Clip, part)) });
        }
    }

    /// <summary>Draws the rounded frame that buttons and fields share.</summary>
    /// <param name="place">Place of the control in the window.</param>
    /// <param name="fill">Color inside the line.</param>
    /// <param name="look">Look that decides the color of the line, and whether the frame has the focus outline.</param>
    /// <returns>Place of the content, inside <see cref="Theme.FramePadding"/>.</returns>
    public Rectangle Frame(Rectangle place, Color fill, ControlLook look)
    {
        var theme = Theme.Current;

        var line = look.State switch
        {
            _ when look.HasFocusRing => theme.FocusedFrameLine,
            ControlState.Hovered => theme.HoveredFrameLine,
            ControlState.Pressed => theme.PressedFrameLine,
            ControlState.Disabled => theme.DisabledFrameLine,
            _ => theme.FrameLine,
        };

        Box(place, fill, Theme.FrameRadius);
        Border(place, line, radius: Theme.FrameRadius);

        if (look.HasFocusRing)
        {
            AddFocusOutline(place);
        }

        var padding = Theme.FramePadding;
        var left = place.Left + Scale.ToPixels(padding.Left);
        var top = place.Top + Scale.ToPixels(padding.Top);
        var right = place.Right - Scale.ToPixels(padding.Right);
        var bottom = place.Bottom - Scale.ToPixels(padding.Bottom);

        return Rectangle.FromLTRB(left, top, right, bottom);
    }

    /// <summary>Draws the frame of a button, with the fill for the state.</summary>
    /// <inheritdoc cref="Frame"/>
    public Rectangle ButtonFrame(Rectangle place, ControlLook look)
    {
        var theme = Theme.Current;

        var fill = look.State switch
        {
            ControlState.Hovered => theme.HoverAccent,
            ControlState.Pressed => theme.Accent,
            ControlState.Disabled => theme.DisabledButton,
            _ => theme.Border,
        };

        return Frame(place, fill, look);
    }

    /// <summary>Fills a button or menu in the title bar while hovered or pressed.</summary>
    /// <param name="place">Place of the button in the window.</param>
    /// <param name="state">State of the button.</param>
    /// <param name="hovered">Color under the pointer.</param>
    /// <param name="mark">Color of the icon or mark. A pressed button mixes a quarter of this color into the fill.</param>
    public void TitleBarFill(Rectangle place, ControlState state, Color hovered, Color mark)
    {
        if (state == ControlState.Hovered)
        {
            Box(place, hovered);
        }
        else if (state == ControlState.Pressed)
        {
            Box(place, Theme.Mix(hovered, mark, 0.25f));
        }
    }

    /// <summary>Adds the focus outline around a frame. The outline lies over the neighbours of the control.</summary>
    private void AddFocusOutline(Rectangle place)
    {
        var width = Scale.ToPixels(Theme.FocusOutlineWidth);

        FocusOutlines.Add(CreateRect(Rectangle.Inflate(place, width, width), Theme.Current.FocusOutline) with
        {
            Radii = new Vector4(Scale.ToPixels(Theme.FrameRadius) + width),
            LineWidth = width,
        });
    }

    /// <summary>
    /// Draws the picture of a viewport at the upper left corner of the place, without scaling.
    /// A larger picture is cut, and a smaller one leaves the rest free.
    /// </summary>
    public void Picture(Rectangle place, IViewport viewport)
    {
        drawList.AddViewport(viewport, place);

        // Empty without a picture, so nothing is drawn
        var size = viewport.PictureSize;
        var shown = place with { Width = Math.Min(size.Width, place.Width), Height = Math.Min(size.Height, place.Height) };

        if (IsVisible(shown))
        {
            AddTexture(shown, TextureKind.Picture, Point.Empty, Color.White, viewport);
        }
    }

    /// <summary>Draws a text from the upper left corner of the place. A line that is too wide is cut with "...".</summary>
    /// <param name="place">Place of the text in the window.</param>
    /// <param name="text">Text to draw.</param>
    /// <param name="fontSize">Font size in pixels per em.</param>
    /// <param name="color">Color of all glyphs but emoji.</param>
    /// <param name="wraps">Whether the lines wrap at the width of the place.</param>
    public void Text(Rectangle place, ShapedText text, int fontSize, Color color, bool wraps = false)
    {
        var wrapWidth = wraps ? place.Width : int.MaxValue;
        var baseline = place.Y + text.Font.GetBaseline(fontSize);
        var piece = 0;

        while (piece < text.PieceCount)
        {
            var line = text.GetLine(piece, fontSize, wrapWidth);

            if (line.Width <= place.Width)
            {
                DrawGlyphs(text, line, line.EndGlyph, place.X, baseline, fontSize, color);
            }
            else
            {
                DrawCutLine(text, line, place, baseline, fontSize, color);
            }

            baseline += text.Font.GetLineHeight(fontSize);
            piece = line.EndPiece;
        }
    }

    /// <summary>Shapes a text for <see cref="UncutText"/>. Creates no objects after the first call.</summary>
    /// <inheritdoc cref="Fonts.ShapeChanging"/>
    public ShapedText Shape(string text, ShapedText? last) => fonts.ShapeChanging(text, last);

    /// <summary>Draws a text of one line that only the clip cuts.</summary>
    /// <param name="position">Upper left corner of the text in the window.</param>
    /// <inheritdoc cref="Text"/>
    public void UncutText(Point position, ShapedText text, int fontSize, Color color)
        => Text(new Rectangle(position, new Size(int.MaxValue, 0)), text, fontSize, color);

    /// <summary>Draws a line below one character of a text on one line.</summary>
    /// <param name="index">Index of the character in the text.</param>
    /// <inheritdoc cref="UncutText"/>
    public void Underline(Point position, ShapedText text, int fontSize, int index, Color color)
    {
        var left = position.X + (int)MathF.Round(text.GetPosition(index) * fontSize);
        var right = position.X + (int)MathF.Round(text.GetPosition(index + 1) * fontSize);
        var top = position.Y + text.Font.GetBaseline(fontSize) + LineWidth;

        Box(new Rectangle(left, top, right - left, LineWidth), color);
    }

    /// <summary>Draws a text of one line, centered in the place. A text that is too wide is cut with "...".</summary>
    /// <inheritdoc cref="Text"/>
    public void CenteredText(Rectangle place, ShapedText text, int fontSize, Color color)
    {
        var line = text.GetLine(0, fontSize, int.MaxValue);
        var width = line.Width <= place.Width ? line.Width : GetCutWidth(text, line, fontSize, place.Width);
        var height = text.Font.GetLineHeight(fontSize);

        var left = place.X + (place.Width - width) / 2;
        var top = place.Y + (place.Height - height) / 2;

        Text(new Rectangle(left, top, width, height), text, fontSize, color);
    }

    /// <summary>Whether a line fits into a width in pixels, or at least one letter in front of "...".</summary>
    public bool ShowsLetter(ShapedText text, int fontSize, int width)
    {
        var line = text.GetLine(0, fontSize, int.MaxValue);
        return line.Width <= width || text.GetFittingEnd(line, fontSize, width - GetDotsWidth(fontSize)) > line.FirstGlyph;
    }

    private int GetDotsWidth(int fontSize) => fonts.Shape("...").GetLine(0, fontSize, int.MaxValue).Width;

    /// <summary>Gets the width of a line in pixels after <see cref="DrawCutLine"/> has cut the line to a width.</summary>
    private int GetCutWidth(ShapedText text, TextLine line, int fontSize, int width)
    {
        var dotsWidth = GetDotsWidth(fontSize);
        var end = text.GetFittingEnd(line, fontSize, width - dotsWidth);

        return Math.Min(text.GetWidth(line, end, fontSize) + dotsWidth, width);
    }

    private void DrawCutLine(ShapedText text, TextLine line, Rectangle place, int baseline, int fontSize, Color color)
    {
        var dots = fonts.Shape("...");
        var dotsLine = dots.GetLine(0, fontSize, int.MaxValue);

        var end = text.GetFittingEnd(line, fontSize, place.Width - dotsLine.Width);
        var dotsEnd = dots.GetFittingEnd(dotsLine, fontSize, place.Width);

        var right = DrawGlyphs(text, line, end, place.X, baseline, fontSize, color);
        DrawGlyphs(dots, dotsLine, dotsEnd, right, baseline, fontSize, color);
    }

    /// <summary>Draws the glyphs of a line until <paramref name="end"/>, which is excluded.</summary>
    /// <returns>Right end of the last glyph.</returns>
    private float DrawGlyphs(ShapedText text, TextLine line, int end, float left, int baseline, int fontSize, Color color)
    {
        var right = left;

        foreach (var glyph in text.Glyphs[line.FirstGlyph..end])
        {
            right = left + (glyph.End - line.Start) * fontSize;

            if (glyph.Font != null)
            {
                var origin = new Vector2(left + (glyph.Origin.X - line.Start) * fontSize, baseline + glyph.Origin.Y * fontSize);

                // Rasterize ASCII at once, or most text would disappear for a frame at a new font size
                var isUrgent = glyph.Font == text.Font && char.IsAscii(text.Text[glyph.Cluster]);
                DrawGlyph(glyph.Font, glyph.Id, origin, fontSize, color, isUrgent);
            }
        }

        return right;
    }

    private void DrawGlyph(FontFace font, ushort id, Vector2 origin, int fontSize, Color color, bool isUrgent)
    {
        var steps = MathF.Round(origin.X * GlyphKey.StepsPerPixel);
        var x = (int)MathF.Floor(steps / GlyphKey.StepsPerPixel);
        var step = (int)steps - x * GlyphKey.StepsPerPixel;
        var glyph = fonts.GetGlyph(new GlyphKey(font, id, fontSize, step), isUrgent);
        DrawImage(glyph, new Point(x, (int)MathF.Round(origin.Y)), color);
    }

    /// <summary>Draws an icon at the upper left corner of a square place. The place stays empty until the icon is rasterized.</summary>
    /// <param name="place">Place of the icon in the window.</param>
    /// <param name="icon">Icon to draw.</param>
    public void Icon(Rectangle place, Icon icon)
    {
        var glyph = fonts.GetIcon(icon, place.Width);
        LacksIcons |= glyph.Image == null;
        DrawImage(glyph, place.Location, Color.White);
    }

    /// <summary>Draws two smooth lines between the opposite corners of a square place.</summary>
    /// <param name="place">Place in the window. The ends of the lines reach a little further.</param>
    /// <param name="lineWidth">Width of the lines in pixels.</param>
    /// <param name="color">Color of the lines.</param>
    public void Cross(Rectangle place, int lineWidth, Color color)
    {
        var glyph = fonts.GetGlyph(new GlyphKey(CrossSource.Instance, (ushort)lineWidth, place.Width, Step: 0), isUrgent: true);
        DrawImage(glyph, place.Location, color);
    }

    /// <summary>Draws a triangle that points to the left or right, and fills the height of a square place.</summary>
    public void Triangle(Rectangle place, bool pointsRight, Color color)
    {
        var glyph = fonts.GetGlyph(new GlyphKey(TriangleSource.Instance, (ushort)(pointsRight ? 1 : 0), place.Width, Step: 0), isUrgent: true);
        DrawImage(glyph, place.Location, color);
    }

    /// <summary>Draws a glyph, icon or mark that is in an atlas.</summary>
    private void DrawImage(Glyph glyph, Point origin, Color color)
    {
        if (glyph.AtlasPlace is not { } atlasPlace)
        {
            return;
        }

        var image = glyph.Image!;
        var place = image.Bounds;
        place.Offset(origin);

        if (!IsVisible(place))
        {
            return;
        }

        if (image.HasColors)
        {
            AddTexture(place, TextureKind.ColorGlyph, atlasPlace, Color.FromArgb(color.A, Color.White));
        }
        else
        {
            AddTexture(place, TextureKind.Glyph, atlasPlace, color);
        }
    }

    /// <summary>Adds a rectangle with a part of a texture.</summary>
    /// <param name="place">Place of the rectangle in the window.</param>
    /// <param name="texture">Texture that contains the part.</param>
    /// <param name="origin">Texel at the upper left corner of the rectangle.</param>
    /// <param name="color">Color that is multiplied with the texture.</param>
    /// <param name="viewport">Owner of the picture, or null for a glyph.</param>
    private void AddTexture(Rectangle place, TextureKind texture, Point origin, Color color, IViewport? viewport = null)
    {
        drawList.Add(CreateRect(place, color) with
        {
            TextureOrigin = new Vector2(origin.X, origin.Y),
            Texture = texture,
        }, viewport);
    }

    private void Add(Rectangle place, Color color, int radius, int lineWidth)
    {
        if (!IsVisible(place))
        {
            return;
        }

        // A larger radius would make the corners overlap, and a small box would vanish
        var largestRadius = Math.Min(place.Width, place.Height) / 2f;

        drawList.Add(CreateRect(place, color) with
        {
            Radii = new Vector4(Math.Min(Scale.ToPixels(radius), largestRadius)),
            LineWidth = Scale.ToPixels(lineWidth),
        });
    }

    /// <summary>Creates a filled rectangle of one color, with the clip of the current control.</summary>
    private DrawRect CreateRect(Rectangle place, Color color)
    {
        var premultiplied = ToPremultiplied(color);

        return new DrawRect
        {
            Place = ToEdges(place),
            Clip = ToEdges(Clip),
            TopLeftColor = premultiplied,
            TopRightColor = premultiplied,
            BottomLeftColor = premultiplied,
            BottomRightColor = premultiplied,
        };
    }

    private bool IsVisible(Rectangle place)
    {
        var visible = Rectangle.Intersect(place, Clip);
        return visible.Width > 0 && visible.Height > 0;
    }

    private static Vector4 ToEdges(Rectangle rectangle) => new(rectangle.Left, rectangle.Top, rectangle.Right, rectangle.Bottom);

    /// <summary>Converts a color to premultiplied alpha, packed with red in the lowest byte.</summary>
    private static uint ToPremultiplied(Color color)
    {
        var alpha = color.A;

        return Multiply(color.R) | Multiply(color.G) << 8 | Multiply(color.B) << 16 | (uint)alpha << 24;

        uint Multiply(byte channel) => (uint)((channel * alpha + 127) / 255);
    }
}
