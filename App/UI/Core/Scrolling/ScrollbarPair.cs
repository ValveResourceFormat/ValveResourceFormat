using System.Drawing;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Core;

/// <summary>Scrollbars below and at the right of a control that paints rows of cells.</summary>
internal sealed class ScrollbarPair
{
    /// <summary>Position in rows.</summary>
    public Scrollbar Vertical { get; } = new(isHorizontal: false, stopsAtUnits: true);

    /// <summary>Position in cells.</summary>
    public Scrollbar Horizontal { get; } = new(isHorizontal: true, stopsAtUnits: false);

    /// <summary>Scrollbar that was pressed last, or null after a press beside both.</summary>
    private Scrollbar? Pressed;

    /// <summary>Whether the last press was on a scrollbar.</summary>
    public bool IsPressed => Pressed != null;

    public bool CanScroll => Vertical.CanScroll || Horizontal.CanScroll;

    /// <summary>Repeats a held press beside a thumb, and requests the frames of a motion. Call in each build.</summary>
    /// <param name="ui">Builder of the window.</param>
    /// <param name="isHeld">Whether a mouse button is held since a press on the control.</param>
    public void Update(Ui ui, bool isHeld)
    {
        Vertical.Update(ui, isHeld && Pressed == Vertical);
        Horizontal.Update(ui, isHeld && Pressed == Horizontal);
    }

    /// <summary>Places the scrollbars that the content needs. The horizontal one can take the space of the last rows.</summary>
    /// <param name="place">Place of the content with both scrollbars, in pixels of the window.</param>
    /// <param name="rows">Number of rows.</param>
    /// <param name="width">Width of the content in pixels.</param>
    /// <param name="cell">Size of a cell in pixels.</param>
    /// <param name="scale">Scale of the window.</param>
    /// <param name="spaceAbove">Height above the vertical scrollbar for another control, in pixels. The column of the scrollbar then always stays free.</param>
    /// <returns>Place that is left for the content.</returns>
    public Rectangle Arrange(Rectangle place, long rows, long width, Size cell, Scale scale, int spaceAbove = 0)
    {
        var barWidth = scale.ToPixels(Theme.ScrollbarWidth);
        var withoutColumn = Math.Max(place.Width - barWidth, 0);
        var withoutBar = Math.Max(place.Height - barWidth, 0);
        var height = rows * cell.Height;
        var hasColumn = spaceAbove > 0 || height > place.Height;
        var freeWidth = hasColumn ? withoutColumn : place.Width;

        if (width > freeWidth)
        {
            hasColumn |= height > withoutBar;
            place.Height = withoutBar;
        }

        if (hasColumn)
        {
            place.Width = withoutColumn;
        }

        var vertical = new Rectangle(place.Right, place.Y + spaceAbove, barWidth, Math.Max(place.Height - spaceAbove, 0));
        var horizontal = new Rectangle(place.X, place.Bottom, place.Width, barWidth);
        Vertical.SetSizes(rows, (double)place.Height / cell.Height, cell.Height, vertical);
        Horizontal.SetSizes((double)width / cell.Width, (double)place.Width / cell.Width, cell.Width, horizontal);
        return place;
    }

    /// <summary>Scrolls by the wheel. Shift turns up and down into left and right.</summary>
    public void Turn(Ui ui, in InputEvent input)
    {
        if (input.Wheel.Y != 0 && !input.Modifiers.HasFlag(KeyModifiers.Shift))
        {
            Vertical.Turn(ui, -input.Wheel.Y);
        }

        Horizontal.TurnSideways(ui, input);
    }

    /// <summary>Presses the scrollbar at the pointer with the left button. Call for each press on the control.</summary>
    /// <returns>Whether a scrollbar is pressed.</returns>
    public bool Press(Ui ui, in InputEvent input)
    {
        Pressed = null;

        if (input.Button != MouseButton.Left)
        {
            return false;
        }

        if (Vertical.Press(ui, input.Position))
        {
            Pressed = Vertical;
        }
        else if (Horizontal.Press(ui, input.Position))
        {
            Pressed = Horizontal;
        }

        return IsPressed;
    }

    /// <summary>Moves the pressed scrollbar with the pointer.</summary>
    public void Drag(Point position) => Pressed?.Drag(position);

    /// <summary>Updates the shown offsets for the frame that is painted next.</summary>
    public void Show()
    {
        Vertical.Show();
        Horizontal.Show();
    }

    /// <param name="painter">Painter of the control.</param>
    /// <param name="isHovered">Whether the pointer can press the scrollbars.</param>
    public void Draw(Painter painter, bool isHovered)
    {
        Vertical.Draw(painter, isHovered);
        Horizontal.Draw(painter, isHovered);
    }
}
