using System.Drawing;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Rectangle that a drag from empty space opens over the content of a list, which can scroll meanwhile.</summary>
internal sealed class SelectionRectangle
{
    /// <summary>Position of the press in pixels of the content.</summary>
    private Point Start;

    /// <summary>Last pointer position in pixels of the window.</summary>
    private Point Pointer;

    /// <summary>Y of the last <see cref="InputEvent.ScreenEdge"/>.</summary>
    private int ScreenEdge;

    /// <summary>Whether the mouse button is held since a press on empty space.</summary>
    public bool IsPressed { get; private set; }

    /// <summary>Whether the pointer has moved since that press, which shows the rectangle.</summary>
    public bool IsDragged { get; private set; }

    /// <summary>Begins at a press on empty space.</summary>
    /// <param name="position">Position of the press in pixels of the window.</param>
    /// <param name="area">Visible part of the content in pixels of the window.</param>
    /// <param name="offset">Distance in pixels that the content is scrolled down.</param>
    public void Press(Point position, Rectangle area, int offset)
    {
        Start = new Point(position.X - area.X, position.Y - area.Y + offset);
        IsPressed = true;
        IsDragged = false;
    }

    public void MoveTo(in InputEvent input)
    {
        Pointer = input.Position;
        ScreenEdge = input.ScreenEdge.Y;
        IsDragged = true;
    }

    public void End()
    {
        IsPressed = false;
        IsDragged = false;
    }

    /// <summary>Gets the place in pixels of the content. A pointer beside the visible part counts at its edge.</summary>
    /// <inheritdoc cref="Press" path="/param"/>
    public Rectangle GetPlace(Rectangle area, int offset)
    {
        var x = Math.Max(Math.Min(Pointer.X, area.Right - 1), area.Left) - area.X;
        var y = Math.Max(Math.Min(Pointer.Y, area.Bottom - 1), area.Top) - area.Y + offset;
        return Rectangle.FromLTRB(Math.Min(Start.X, x), Math.Min(Start.Y, y), Math.Max(Start.X, x) + 1, Math.Max(Start.Y, y) + 1);
    }

    /// <summary>Whether the pointer is below the press, or level with it.</summary>
    /// <param name="place">Result of <see cref="GetPlace"/>.</param>
    public bool OpensDown(Rectangle place) => place.Top == Start.Y;

    /// <summary>Whether the pointer is to the right of the press, or level with it.</summary>
    /// <param name="place">Result of <see cref="GetPlace"/>.</param>
    public bool OpensRight(Rectangle place) => place.Left == Start.X;

    /// <summary>Gets the pixels per second that the content scrolls down while the pointer is above or below the visible part.</summary>
    /// <param name="area">Visible part of the content in pixels of the window.</param>
    /// <param name="scale">Scale of the window.</param>
    public double GetScrollSpeed(Rectangle area, Scale scale) => DragScroll.GetSpeed(Pointer.Y, area.Top, area.Bottom, ScreenEdge, scale);
}
