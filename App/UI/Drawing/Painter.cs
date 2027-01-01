using System.Drawing;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Drawing;

/// <summary>Drawing functions for controls. Places and font sizes are in pixels of the window, and all other sizes at 100% scale.</summary>
internal sealed class Painter(DrawList drawList, Fonts fonts)
{
    private Rectangle Clip;

    /// <summary>Control of the current <see cref="Draw"/>, or null outside.</summary>
    private Control? Drawn;

    /// <summary>Rectangles that <see cref="EndLayer"/> draws over all controls of the layer, like focus outlines.</summary>
    private readonly List<DrawRect> Overlays = [];

    /// <summary>Whether all new glyphs and icons are urgent in the current build.</summary>
    private bool IsBuildUrgent;

    public Scale Scale { get; private set; }

    /// <summary>Width of a thin line in pixels, which is 1 at 100% scale.</summary>
    public int LineWidth => Scale.ToPixels(1);

    /// <summary>Clears the draw list for a new build.</summary>
    /// <param name="window">Size of the window in pixels.</param>
    /// <param name="scale">Scale of the window.</param>
    /// <param name="isUrgent">Whether to rasterize all new glyphs and icons at once and not in the background.</param>
    public void Begin(Size window, Scale scale, bool isUrgent)
    {
        drawList.Begin(window);
        Scale = scale;
        Clip = new Rectangle(Point.Empty, window);
        IsBuildUrgent = isUrgent;
    }

    /// <summary>Draws what lies over all controls of a layer. Call after the last one.</summary>
    public void EndLayer()
    {
        foreach (var overlay in Overlays)
        {
            drawList.Add(overlay);
        }

        Overlays.Clear();
    }

    /// <summary>Draws a control, unless the control is hidden or fully clipped.</summary>
    public void Draw(Control control)
    {
        Clip = control.Clip;
        control.IsCut = false;

        if (control.IsHidden || !IsVisible(control.Place))
        {
            return;
        }

        Drawn = control;
        control.Call(static (control, painter) => control.Draw(painter), this);
        Drawn = null;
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

    /// <summary>Fills a rectangle with a gradient between the colors of the four corners.</summary>
    public void Gradient(Rectangle place, Color topLeft, Color topRight, Color bottomLeft, Color bottomRight)
    {
        if (!IsVisible(place))
        {
            return;
        }

        drawList.Add(CreateRect(place, topLeft) with
        {
            TopRightColor = ToPremultiplied(topRight),
            BottomLeftColor = ToPremultiplied(bottomLeft),
            BottomRightColor = ToPremultiplied(bottomRight),
        });
    }

    /// <summary>Draws a line along the inside of the edges of a rectangle.</summary>
    /// <param name="place">Place of the rectangle in the window, line included.</param>
    /// <param name="color">Color of the line.</param>
    /// <param name="width">Width of the line.</param>
    /// <param name="radius">Radius of all four corners.</param>
    public void Border(Rectangle place, Color color, int width = 1, int radius = 0) => Add(place, color, radius, width);

    /// <summary>Draws a part of a circle as a line with round ends, made of dots that overlap.</summary>
    /// <param name="place">Square place of the whole circle in the window, line included.</param>
    /// <param name="color">Opaque color of the line.</param>
    /// <param name="width">Width of the line.</param>
    /// <param name="start">Start of the line in turns, clockwise from the right.</param>
    /// <param name="length">Length of the line in turns.</param>
    public void Arc(Rectangle place, Color color, int width, float start, float length)
    {
        if (!IsVisible(place))
        {
            return;
        }

        var dotRadius = Scale.ToPixels(width) / 2f;
        var radius = place.Width / 2f - dotRadius;
        var center = new Vector2(place.X, place.Y) + new Vector2(place.Width / 2f);

        // At a distance of their radius, the edge of the dots looks straight
        var steps = (int)MathF.Ceiling(MathF.Tau * length * radius / dotRadius);
        var dot = CreateRect(place, color) with { Radii = new Vector4(dotRadius) };

        for (var i = 0; i <= steps; i++)
        {
            var (sin, cos) = MathF.SinCos(MathF.Tau * (start + length * i / steps));
            var middle = center + new Vector2(cos, sin) * radius;

            drawList.Add(dot with { Place = new Vector4(middle - new Vector2(dotRadius), middle.X + dotRadius, middle.Y + dotRadius) });
        }
    }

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

    /// <summary>Draws the background of a popup, with a shadow and a line around.</summary>
    /// <param name="place">Place of the popup in the window, line included.</param>
    /// <param name="fill">Color inside the line.</param>
    /// <param name="line">Color of the line.</param>
    /// <param name="radius">Radius of all four corners.</param>
    public void PopupFrame(Rectangle place, Color fill, Color line, int radius)
    {
        Shadow(place, radius);
        Box(place, fill, radius);
        Border(place, line, radius: radius);
    }

    /// <summary>Draws the thin line between two tabs, half as high as their row.</summary>
    /// <param name="row">Place with the top and height of the tabs.</param>
    /// <param name="left">Right edge of the left tab.</param>
    /// <param name="right">Left edge of the right tab.</param>
    public void TabSeparator(Rectangle row, int left, int right)
    {
        var middle = left + (right - left - LineWidth) / 2;

        Box(new Rectangle(middle, row.Y + row.Height / 4, LineWidth, row.Height / 2), Theme.Current.Border);
    }

    /// <summary>Fills the shape of a selected tab, whose lower corners curve outwards beside the place.</summary>
    /// <param name="place">Place of the tab in the window.</param>
    /// <param name="color">Color of the shape.</param>
    /// <param name="radius">Radius of all four corners.</param>
    public void TabShape(Rectangle place, Color color, int radius)
    {
        var corner = Scale.ToPixels(radius);

        // A new tab begins without a width
        var upperCorner = Math.Min(corner, place.Width / 2f);

        if (IsVisible(place))
        {
            drawList.Add(CreateRect(place, color) with { Radii = new Vector4(upperCorner, upperCorner, 0, 0) });
        }

        AddOutwardCorners(place, color, corner, lineWidth: Math.Min(corner, place.Width));
    }

    /// <summary>Draws a thin line along the inside of a <see cref="TabShape"/>.</summary>
    /// <inheritdoc cref="TabShape"/>
    public void TabBorder(Rectangle place, Color color, int radius)
    {
        var corner = Scale.ToPixels(radius);
        var aboveCorners = Rectangle.FromLTRB(place.Left, place.Top, place.Right, place.Bottom - corner);

        // The line at the lower edge of this rectangle is clipped
        drawList.Add(CreateRect(place, color) with
        {
            Clip = ToEdges(Rectangle.Intersect(Clip, aboveCorners)),
            Radii = new Vector4(corner, corner, 0, 0),
            LineWidth = LineWidth,
        });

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
            if (IsVisible(part))
            {
                drawList.Add(CreateRing(center, part, color, corner, lineWidth));
            }
        }
    }

    /// <summary>Rounds the upper corners of the content below a place, also over controls that are drawn later.</summary>
    /// <param name="place">Place above the content.</param>
    /// <param name="color">Color that shows in the cut off corners.</param>
    /// <param name="radius">Radius of the corners.</param>
    /// <param name="isOnlyLeft">Whether the upper right corner stays square.</param>
    public void RoundCornersBelow(Rectangle place, Color color, int radius, bool isOnlyLeft = false)
    {
        var corner = Scale.ToPixels(radius);

        AddCorner(new Point(place.Left + corner, place.Bottom + corner), new Rectangle(place.Left, place.Bottom, corner, corner));

        if (!isOnlyLeft)
        {
            AddCorner(new Point(place.Right - corner, place.Bottom + corner), new Rectangle(place.Right - corner, place.Bottom, corner, corner));
        }

        void AddCorner(Point center, Rectangle part)
        {
            // A ring as wide as the radius reaches beyond the far corner of the part
            if (IsVisible(part))
            {
                Overlays.Add(CreateRing(center, part, color, corner, lineWidth: corner));
            }
        }
    }

    /// <summary>Creates a ring that only shows inside of <paramref name="part"/>.</summary>
    /// <param name="center">Center of the ring.</param>
    /// <param name="part">Part of the window in which the ring shows.</param>
    /// <param name="color">Color of the ring.</param>
    /// <param name="corner">Inner radius of the ring in pixels.</param>
    /// <param name="lineWidth">Width of the ring in pixels.</param>
    private DrawRect CreateRing(Point center, Rectangle part, Color color, int corner, int lineWidth)
    {
        var width = corner + lineWidth;
        var ring = new Rectangle(center.X - width, center.Y - width, width * 2, width * 2);

        return CreateRect(ring, color) with
        {
            Clip = ToEdges(Rectangle.Intersect(Clip, part)),
            Radii = new Vector4(width),
            LineWidth = lineWidth,
        };
    }

    /// <summary>Draws the rounded frame that buttons and fields share.</summary>
    /// <param name="place">Place of the control in the window.</param>
    /// <param name="fill">Color inside the line.</param>
    /// <param name="look">Look that decides the color of the line, and whether the frame has the focus outline.</param>
    /// <param name="isDefault">Whether the line stands out, for the default button of a dialog or a button that is on.</param>
    public void Frame(Rectangle place, Color fill, ControlLook look, bool isDefault = false)
    {
        var theme = Theme.Current;

        var line = look.State switch
        {
            _ when look.HasFocusRing => theme.FocusedFrameLine,
            ControlState.Hovered => theme.HoveredFrameLine,
            ControlState.Pressed => theme.PressedFrameLine,
            ControlState.Disabled => theme.DisabledFrameLine,
            _ when isDefault => theme.Accent,
            _ => theme.FrameLine,
        };

        Box(place, fill, Theme.FrameRadius);
        Border(place, line, radius: Theme.FrameRadius);

        if (look.HasFocusRing)
        {
            FocusOutline(place, Theme.FrameRadius);
        }
    }

    /// <summary>Draws the frame of a button, with the fill for the state.</summary>
    /// <param name="isOn">Whether a toggle is on or the list of a dropdown is open. Looks the same under the pointer.</param>
    /// <param name="accent">How much the button stands out.</param>
    /// <inheritdoc cref="Frame"/>
    public void ButtonFrame(Rectangle place, ControlLook look, bool isDefault = false, bool isOn = false, ButtonAccent accent = ButtonAccent.None)
    {
        var theme = Theme.Current;

        if (isOn && look.State == ControlState.Hovered)
        {
            look = look with { State = ControlState.Normal };
        }

        var isFilled = isOn || accent == ButtonAccent.Soft;

        var fill = look.State switch
        {
            ControlState.Hovered when isFilled || accent == ButtonAccent.Strong => theme.HoverAccent,
            ControlState.Pressed when accent == ButtonAccent.Strong => theme.HoverAccent,

            // Weaker than a button that is on
            ControlState.Hovered => Theme.Mix(theme.Border, theme.HoverAccent, 0.5f),
            ControlState.Pressed => theme.Accent,
            ControlState.Disabled => theme.DisabledButton,
            _ when isFilled => theme.HoverAccent,
            _ when accent == ButtonAccent.Strong => theme.Accent,
            _ => theme.Border,
        };

        var standsOut = isDefault || isOn || accent != ButtonAccent.None;
        Frame(place, fill, look, standsOut);
    }

    /// <summary>Draws the frame of a button without a line. It has a fill only under the pointer, while pressed and while on.</summary>
    /// <param name="place">Place of the control in the window.</param>
    /// <param name="look">Look that decides the fill, and whether the frame has the focus outline.</param>
    /// <param name="isOn">Whether a toggle is on or a popover is open.</param>
    public void FlatButtonFrame(Rectangle place, ControlLook look, bool isOn = false)
    {
        var theme = Theme.Current;

        if (isOn || look.State == ControlState.Pressed)
        {
            Box(place, theme.SelectedRow, Theme.FrameRadius);
        }
        else if (look.State == ControlState.Hovered)
        {
            Box(place, theme.HoveredRow, Theme.FrameRadius);
        }

        if (look.HasFocusRing)
        {
            FocusFrame(place, Theme.FrameRadius);
        }
    }

    /// <summary>Fills a button or menu in the title bar while hovered or pressed.</summary>
    /// <param name="place">Place of the button in the window.</param>
    /// <param name="state">State of the button.</param>
    /// <param name="hovered">Color under the pointer.</param>
    /// <param name="mark">Color of the icon or mark. A pressed button mixes a quarter of this color into the fill.</param>
    /// <param name="radius">Radius of all four corners.</param>
    public void TitleBarFill(Rectangle place, ControlState state, Color hovered, Color mark, int radius = 0)
    {
        if (state == ControlState.Hovered)
        {
            Box(place, hovered, radius);
        }
        else if (state == ControlState.Pressed)
        {
            Box(place, Theme.Mix(hovered, mark, 0.25f), radius);
        }
    }

    /// <summary>Draws the focus line along the inside of a place, and the focus outline around.</summary>
    /// <inheritdoc cref="FocusOutline"/>
    public void FocusFrame(Rectangle place, int radius)
    {
        Border(place, Theme.Current.FocusedFrameLine, radius: radius);
        FocusOutline(place, radius);
    }

    /// <summary>Draws the focus outline around a frame or knob, over the neighbours of the control.</summary>
    /// <param name="place">Place of the frame in the window. The outline is outside.</param>
    /// <param name="radius">Radius of all four corners of the frame.</param>
    public void FocusOutline(Rectangle place, int radius)
    {
        var width = Scale.ToPixels(Theme.FocusOutlineWidth);
        var largestRadius = Math.Min(place.Width, place.Height) / 2f;
        var clip = Clip;

        // A frame at the edge of a scroll area gets a whole outline, and a cut frame a cut one
        if (clip.Contains(place))
        {
            clip.Inflate(width, width);
        }

        Overlays.Add(CreateRect(Rectangle.Inflate(place, width, width), Theme.Current.FocusOutline) with
        {
            Clip = ToEdges(clip),
            Radii = new Vector4(Math.Min(Scale.ToPixels(radius), largestRadius) + width),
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

    /// <summary>Draws an image in its own size.</summary>
    /// <param name="position">Upper left corner of the image in the window.</param>
    /// <param name="image">Image to draw.</param>
    public void Image(Point position, Image image)
    {
        var place = new Rectangle(position, image.Size);

        if (IsVisible(place))
        {
            AddTexture(place, TextureKind.Image, Point.Empty, Color.White, image);
        }
    }

    /// <summary>Draws a text from the upper left corner of the place. A line that is too wide is cut with "...".</summary>
    /// <param name="place">Place of the text in the window.</param>
    /// <param name="text">Text to draw.</param>
    /// <param name="fontSize">Font size in pixels per em.</param>
    /// <param name="color">Color of all glyphs but emoji.</param>
    /// <param name="wraps">Whether the lines wrap at the width of the place.</param>
    /// <param name="alignment">Position of each line that fits in the width of the place.</param>
    /// <param name="lineLimit">Largest number of lines of a text that wraps. The last one is cut with "...".</param>
    public void Text(Rectangle place, ShapedText text, int fontSize, Color color, bool wraps = false, Alignment alignment = Alignment.Start, int lineLimit = int.MaxValue)
    {
        var wrapWidth = wraps ? place.Width : int.MaxValue;
        var baseline = place.Y + text.Font.GetBaseline(fontSize);
        var line = default(TextLine);

        for (var i = 0; i < lineLimit && line.EndPiece < text.PieceCount; i++)
        {
            // The last line gets the rest of the text, and is cut when too wide
            var width = i == lineLimit - 1 ? int.MaxValue : wrapWidth;
            line = text.GetNextLine(line, fontSize, width);

            if (line.Width <= place.Width)
            {
                var indent = Layout.GetOffset(alignment, place.Width - line.Width);
                DrawGlyphs(text, line, line.EndGlyph, place.X + indent, baseline, fontSize, color);
            }
            else
            {
                DrawCutLine(text, line, place, baseline, fontSize, color, TextCut.End);
            }

            baseline += text.Font.GetLineHeight(fontSize);
        }
    }

    /// <summary>Draws a text of one line.</summary>
    /// <param name="cut">Place of the "..." when the text is too wide.</param>
    /// <inheritdoc cref="Text"/>
    public void CutText(Rectangle place, ShapedText text, int fontSize, Color color, TextCut cut)
    {
        var line = text.GetNextLine(default, fontSize, int.MaxValue);

        if (line.Width <= place.Width)
        {
            Text(place, text, fontSize, color);
            return;
        }

        DrawCutLine(text, line, place, place.Y + text.Font.GetBaseline(fontSize), fontSize, color, cut);
    }

    /// <summary>Shapes a text for <see cref="UncutText"/>. Creates no objects after the first call.</summary>
    /// <inheritdoc cref="Fonts.ShapeChanging"/>
    public ShapedText Shape(ReadOnlySpan<char> text, ShapedText? last, TextFont font = TextFont.Regular) => fonts.ShapeChanging(text, last, font);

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
    /// <param name="underlinedIndex">Index of the character with a line below, or null.</param>
    /// <inheritdoc cref="Text"/>
    public void CenteredText(Rectangle place, ShapedText text, int fontSize, Color color, int? underlinedIndex = null)
    {
        var line = text.GetNextLine(default, fontSize, int.MaxValue);
        var height = text.Font.GetLineHeight(fontSize);

        // A text that is cut takes the whole width
        var left = place.X + Math.Max(place.Width - line.Width, 0) / 2;
        var top = place.Y + (place.Height - height) / 2;

        Text(Rectangle.FromLTRB(left, top, place.Right, top + height), text, fontSize, color);

        if (underlinedIndex is { } index)
        {
            ClipTo(place);
            Underline(new Point(left, top), text, fontSize, index, color);
        }
    }

    /// <summary>Draws a line that is wider than the place, with "..." where the text is cut.</summary>
    private void DrawCutLine(ShapedText text, TextLine line, Rectangle place, int baseline, int fontSize, Color color, TextCut cut)
    {
        var dots = fonts.ShapeDots(text.Font);
        var dotsLine = dots.GetNextLine(default, fontSize, int.MaxValue);

        // The tooltip of the control shows the whole text
        Drawn?.OnTextCut();

        var width = Math.Max(place.Width - dotsLine.Width, 0);

        var tail = cut switch
        {
            TextCut.Middle => text.GetFittingTail(line, fontSize, width / 2),
            TextCut.Start => text.GetFittingTail(line, fontSize, width),
            _ => line with { FirstGlyph = line.EndGlyph, Width = 0 },
        };

        var end = cut == TextCut.Start ? line.FirstGlyph : text.GetFittingEnd(line, fontSize, width - tail.Width);
        var dotsEnd = dots.GetFittingEnd(dotsLine, fontSize, place.Width);

        var right = DrawGlyphs(text, line, end, place.X, baseline, fontSize, color);
        right = DrawGlyphs(dots, dotsLine, dotsEnd, right, baseline, fontSize, color);
        DrawGlyphs(text, tail, tail.EndGlyph, right, baseline, fontSize, color);
    }

    /// <summary>Draws the glyphs of a line until <paramref name="end"/>, which is excluded. Leaves out those beside the clip rectangle.</summary>
    /// <returns>Right end of the last glyph.</returns>
    private float DrawGlyphs(ShapedText text, TextLine line, int end, float left, int baseline, int fontSize, Color color)
    {
        var right = left;

        // A glyph can reach over both ends of its width
        var firstVisible = Clip.Left - fontSize;
        var lastVisible = Clip.Right + fontSize;

        foreach (var glyph in text.Glyphs[line.FirstGlyph..end])
        {
            var glyphLeft = right;
            right = left + (glyph.End - line.Start) * fontSize;
            var isVisible = right >= firstVisible && glyphLeft <= lastVisible;

            if (isVisible && glyph.Font != null)
            {
                var origin = new Vector2(left + (glyph.Origin.X - line.Start) * fontSize, baseline + glyph.Origin.Y * fontSize);

                // Rasterize ASCII at once, or most text would disappear for a frame at a new font size
                var isUrgent = glyph.Font == text.Font && char.IsAscii(text.Text[glyph.Cluster]);
                DrawGlyph(glyph.Font, glyph.Id, origin, fontSize, color, isUrgent);
            }
        }

        return right;
    }

    /// <summary>Draws a character in the font for code. A character of another font gets smaller when it is too wide.</summary>
    /// <param name="position">Upper left corner of the place in the window.</param>
    /// <param name="character">Character with all marks and emoji parts.</param>
    /// <param name="width">Width of the place in pixels.</param>
    /// <param name="fontSize">Font size in pixels per em.</param>
    /// <param name="style">Color and font.</param>
    public void CodeCharacter(Point position, ReadOnlySpan<char> character, int width, int fontSize, TextStyle style)
    {
        var color = style.Color;
        var font = fonts.GetCodeFont(style.Font);
        var baseline = position.Y + font.Face.GetBaseline(fontSize);

        if (character.Length == 1 && char.IsAscii(character[0]))
        {
            if (font.GetGlyph(character[0]) is { } id)
            {
                DrawGlyph(font.Face, id, new Vector2(position.X, baseline), fontSize, color, isUrgent: true);
            }

            return;
        }

        if (character.IsWhiteSpace())
        {
            return;
        }

        var glyphs = fonts.Shape(character, font.Face).Glyphs;
        var left = position.X;

        if (glyphs[^1].Font != font.Face)
        {
            var shapedWidth = glyphs[^1].End;
            fontSize = Math.Clamp((int)(width / shapedWidth), 1, fontSize);
            left += (int)(width - shapedWidth * fontSize) / 2;
        }

        foreach (var glyph in glyphs)
        {
            if (glyph.Font != null)
            {
                var origin = new Vector2(left + glyph.Origin.X * fontSize, baseline + glyph.Origin.Y * fontSize);
                DrawGlyph(glyph.Font, glyph.Id, origin, fontSize, color, isUrgent: false);
            }
        }
    }

    /// <summary>Draws a text in the font for code, with one cell for each <see cref="char"/>.</summary>
    /// <param name="position">Upper left corner of the text in the window.</param>
    /// <param name="text">Text without marks, emoji and wide characters.</param>
    /// <param name="cellWidth">Width of a character in pixels.</param>
    /// <param name="fontSize">Font size in pixels per em.</param>
    /// <param name="style">Color and font.</param>
    public void CodeText(Point position, ReadOnlySpan<char> text, int cellWidth, int fontSize, TextStyle style)
    {
        for (var i = 0; i < text.Length; i++)
        {
            CodeCharacter(position, text.Slice(i, 1), cellWidth, fontSize, style);
            position.X += cellWidth;
        }
    }

    private void DrawGlyph(FontFace font, ushort id, Vector2 origin, int fontSize, Color color, bool isUrgent)
    {
        var steps = MathF.Round(origin.X * GlyphKey.StepsPerPixel);
        var x = (int)MathF.Floor(steps / GlyphKey.StepsPerPixel);
        var step = (int)steps - x * GlyphKey.StepsPerPixel;
        var glyph = fonts.GetGlyph(new GlyphKey(font, id, fontSize, step), isUrgent || IsBuildUrgent);
        DrawImage(glyph, new Point(x, (int)MathF.Round(origin.Y)), color);
    }

    /// <summary>Draws an icon at the upper left corner of a square place. The place stays empty until the icon is rasterized.</summary>
    /// <param name="place">Place of the icon in the window.</param>
    /// <param name="icon">Icon to draw.</param>
    /// <param name="isUrgent">Whether to rasterize a new icon at once and not in the background.</param>
    /// <param name="isDisabled">Whether the icon is more transparent, as on a disabled button.</param>
    public void Icon(Rectangle place, Icon icon, bool isUrgent = false, bool isDisabled = false)
    {
        var glyph = fonts.GetIcon(icon, place.Width, isUrgent || IsBuildUrgent);
        var color = isDisabled ? Theme.DisabledIcon : Color.White;
        DrawImage(glyph, place.Location, color);
    }

    /// <summary>Draws the icon of a button. It reaches into the padding, because the files have free space around the picture.</summary>
    /// <param name="contentPlace">Place inside of the padding.</param>
    /// <inheritdoc cref="Icon"/>
    public void ButtonIcon(Rectangle contentPlace, Icon icon, bool isUrgent = false, bool isDisabled = false)
    {
        var overlap = Scale.ToPixels(Theme.ThinSpacing);
        Icon(Rectangle.Inflate(contentPlace, overlap, overlap), icon, isUrgent, isDisabled);
    }

    /// <summary>Draws two smooth lines between the opposite corners of a square place.</summary>
    /// <param name="place">Place in the window. The ends of the lines reach a little further.</param>
    /// <param name="lineWidth">Width of the lines in pixels.</param>
    /// <param name="color">Color of the lines.</param>
    public void Cross(Rectangle place, int lineWidth, Color color) => DrawMark(LineMark.Cross, lineWidth, place, color);

    /// <summary>Draws a triangle that points to the left or right, and fills the height of a square place.</summary>
    public void Triangle(Rectangle place, bool pointsRight, Color color)
    {
        var direction = pointsRight ? 1 : 0;
        DrawMark(TriangleSource.Instance, direction, place, color);
    }

    /// <summary>Draws the arrow of a tree row, group or dropdown with thin lines, centered in a square place.</summary>
    /// <param name="place">Place in the window. The arrow has the length of one side, and half of that in the direction it points to.</param>
    /// <param name="pointsDown">Whether the arrow points down, and not to the right.</param>
    /// <param name="color">Color of the lines.</param>
    public void Chevron(Rectangle place, bool pointsDown, Color color)
    {
        var mark = pointsDown ? LineMark.ChevronDown : LineMark.ChevronRight;
        DrawMark(mark, LineWidth, place, color);
    }

    /// <summary>Draws a magnifying glass with thin lines across a square place.</summary>
    public void Magnifier(Rectangle place, Color color) => DrawMark(LineMark.Magnifier, LineWidth, place, color);

    /// <summary>Draws the mark of a check box across the width of a square place.</summary>
    /// <param name="place">Place in the window. The ends of the lines reach a little further.</param>
    /// <param name="lineWidth">Width of the lines in pixels.</param>
    /// <param name="color">Color of the lines.</param>
    public void CheckMark(Rectangle place, int lineWidth, Color color) => DrawMark(LineMark.CheckMark, lineWidth, place, color);

    /// <summary>Draws a mark at the upper left corner of a square place.</summary>
    /// <param name="source">Source of the image.</param>
    /// <param name="id">Value of <see cref="GlyphKey.Id"/> for the source.</param>
    /// <param name="place">Place in the window.</param>
    /// <param name="color">Color of the mark.</param>
    private void DrawMark(GlyphSource source, int id, Rectangle place, Color color)
    {
        var glyph = fonts.GetGlyph(new GlyphKey(source, (ushort)id, place.Width, Step: 0), isUrgent: true);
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
    /// <param name="source">Value of <see cref="DrawBatch.Source"/>, or null for a glyph.</param>
    private void AddTexture(Rectangle place, TextureKind texture, Point origin, Color color, object? source = null)
    {
        drawList.Add(CreateRect(place, color) with
        {
            TextureOrigin = new Vector2(origin.X, origin.Y),
            Texture = texture,
        }, source);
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

    private bool IsVisible(Rectangle place) => Rectangle.Intersect(place, Clip).HasArea();

    private static Vector4 ToEdges(Rectangle rectangle) => new(rectangle.Left, rectangle.Top, rectangle.Right, rectangle.Bottom);

    /// <summary>Converts a color to premultiplied alpha, packed with red in the lowest byte.</summary>
    private static uint ToPremultiplied(Color color)
    {
        var alpha = color.A;

        return Multiply(color.R) | Multiply(color.G) << 8 | Multiply(color.B) << 16 | (uint)alpha << 24;

        uint Multiply(byte channel) => (uint)((channel * alpha + 127) / 255);
    }
}
