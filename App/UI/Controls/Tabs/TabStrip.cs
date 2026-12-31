using System.Drawing;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Row of tabs in a <see cref="TabBarBackground"/>, which scrolls them and moves the dragged one.</summary>
internal sealed class TabStrip : Control
{
    /// <summary>Space between two tabs in pixels at 100% scale, an odd number for the thin separator in the middle.</summary>
    private const int Gap = 3;

    public static readonly LayoutStyle Style = new()
    {
        Arrangement = Arrangement.Row,
        Height = Sizing.Grow,
        // Space for the lower corner of a tab that curves outwards
        Padding = new Edges(Theme.LargeRadius, 0, Theme.LargeRadius, 0),
        Gap = Gap,
        SlidesX = true,
    };

    public TabBarBackground Bar => (TabBarBackground)Parent!;

    /// <summary>Tabs at their places in the picture, which move there in a transition.</summary>
    public SlidingRow Pictures { get; } = new();

    /// <summary>Tab that follows the pointer, or null.</summary>
    public TabButton? Dragged { get; private set; }

    /// <summary>Index that <see cref="Dragged"/> gets with the release. The others make room there.</summary>
    public int DropIndex { get; private set; }

    /// <summary>X of the pointer at the last press on a tab in pixels of the window. Null after a press of another button than the left one.</summary>
    private int? PressedX;

    /// <summary>Distance in pixels from the left edge of the tab to the pointer at that press.</summary>
    private int GrabbedAt;

    /// <summary>X of the pointer in pixels of the window, for <see cref="Dragged"/>.</summary>
    private int DragX;

    /// <summary>Left edge of <see cref="Dragged"/> in the picture.</summary>
    private int DraggedLeft;

    /// <summary>Time at which a tab that is held at the end of the bar scrolls again.</summary>
    private TimeSpan NextScroll;

    /// <summary>Distance in pixels that the tabs are scrolled to the left.</summary>
    private int Offset;

    /// <summary>Largest <see cref="Offset"/>, with the last tab at the right end.</summary>
    private int LargestOffset;

    /// <summary>Distance in pixels between the left edges of two tabs, on average.</summary>
    private double Step;

    /// <summary>Width in the last layout, in pixels.</summary>
    private int LastWidth;

    /// <summary>Number of selections from the caller. A new one scrolls the selected tab into view.</summary>
    public int SelectionCount { get; set; }

    /// <summary><see cref="SelectionCount"/> of the last layout, or null to scroll the selected tab into view in the next one.</summary>
    private int? ShownSelectionCount;

    /// <summary>Handles the press of a mouse button on a tab, which can begin a drag.</summary>
    public void Press(TabButton tab, in InputEvent input)
    {
        PressedX = input.Button == MouseButton.Left ? input.Position.X : null;
        GrabbedAt = input.Position.X - tab.Place.X;
    }

    /// <summary>Drags the pressed tab, once the pointer has moved far enough from the press.</summary>
    /// <param name="ui">Builder of the window.</param>
    /// <param name="tab">Tab that was pressed.</param>
    /// <param name="pointerX">X of the pointer in pixels of the window.</param>
    /// <returns>Whether the tab follows the pointer.</returns>
    public bool Drag(Ui ui, TabButton tab, int pointerX)
    {
        if (PressedX is not { } pressedX)
        {
            return false;
        }

        if (Dragged != tab)
        {
            if (Math.Abs(pointerX - pressedX) < ui.Scale.ToPixels(ui.InputSettings.DragDistance))
            {
                return false;
            }

            Dragged = tab;
            NextScroll = ui.Time + ui.InputSettings.RepeatDelay;
        }

        DragX = pointerX;
        return true;
    }

    /// <summary>Lets go of the dragged tab, which slides to a place in sight.</summary>
    public void EndDrag()
    {
        Dragged = null;
        ShownSelectionCount = null;
    }

    /// <summary>Moves the dragged tab to the pointer. Scrolls by one tab after another while the pointer is beyond the end of the bar.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="count">Number of tabs in the new build.</param>
    public void UpdateDrag(Ui ui, int count)
    {
        if (Dragged is { IsHeld: false })
        {
            EndDrag();
        }

        if (Dragged == null || count == 0)
        {
            return;
        }

        var wantedLeft = DragX - GrabbedAt;
        var lowest = ContentPlace.Left;
        var lastTabLeft = lowest + (int)Math.Round((count - 1) * Step);
        var highest = Math.Max(lowest, Math.Min(lastTabLeft, ContentPlace.Right - Dragged.Place.Width));

        if (wantedLeft < lowest && Offset > 0)
        {
            ScrollDrag(ui, -1);
        }
        else if (wantedLeft > highest && Offset < LargestOffset)
        {
            ScrollDrag(ui, 1);
        }

        DraggedLeft = Math.Clamp(wantedLeft, lowest, highest);
        DropIndex = Math.Clamp((int)Math.Round((DraggedLeft - lowest + Offset) / Step), 0, count - 1);
    }

    private void ScrollDrag(Ui ui, int direction)
    {
        if (ui.Time >= NextScroll)
        {
            NextScroll = ui.Time + Transition.Length;
            Scroll(direction);
        }

        ui.WakeAt(NextScroll);
    }

    /// <summary>Scrolls by about one tab, so that the first tab on the side of the direction is whole.</summary>
    /// <param name="direction">-1 for left and 1 for right.</param>
    public void Scroll(int direction)
    {
        // Left end of the strip, or the right one with the gap behind the last visible tab
        var end = direction < 0 ? 0 : ContentPlace.Width + Scale.ToPixels(Gap);
        var tab = Math.Round((Offset + end) / Step) + direction;

        Offset = Math.Clamp((int)Math.Round(tab * Step) - end, 0, LargestOffset);
    }

    /// <summary>Scrolls to the selected tab after a selection or another width. Tabs that don't fit all have the smallest width.</summary>
    public override int Slide(int contentWidth)
    {
        var tabs = Bar.Tabs;
        var gap = Scale.ToPixels(Gap);
        var padding = Place.Width - ContentPlace.Width;

        Step = tabs.Count == 0 ? 0 : (double)(contentWidth - padding + gap) / tabs.Count;
        LargestOffset = Math.Max(contentWidth - Place.Width, 0);

        var showsSelected = SelectionCount != ShownSelectionCount || Place.Width != LastWidth;

        // During a drag, only UpdateDrag scrolls
        if (showsSelected && Dragged == null)
        {
            var left = (int)Math.Round(Bar.SelectedIndex * Step);
            var right = (int)Math.Round((Bar.SelectedIndex + 1) * Step) - gap + padding;

            Offset = Math.Min(Math.Max(Offset, right - Place.Width), left);
            ShownSelectionCount = SelectionCount;
        }

        if (!Bar.HoldsWidths)
        {
            Offset = Math.Clamp(Offset, 0, LargestOffset);
        }

        Bar.LeftArrow!.CanScroll = Offset > 0;
        Bar.RightArrow!.CanScroll = Offset < LargestOffset;

        LastWidth = Place.Width;
        return Offset;
    }

    // Place of the bar, because the strip also moves when the arrow buttons appear
    public override void Animate(Ui ui) => Pictures.Animate(ui, Bar.Place, Bar.Tabs, Scale.ToPixels(Gap), Bar.PlusButton!.Place.Left, Dragged, DraggedLeft);

    /// <summary>Paints the separators between the tabs.</summary>
    public override void Draw(Painter painter)
    {
        if (Bar.HasArrows)
        {
            painter.ClipTo(Place);
        }

        var tabs = Pictures.Shown;

        for (var i = 1; i < tabs.Count; i++)
        {
            if (!tabs[i - 1].HasSeparators || !tabs[i].HasSeparators)
            {
                continue;
            }

            var left = tabs[i - 1].Place.Right;
            var middle = left + (tabs[i].Place.Left - left - painter.LineWidth) / 2;

            painter.Box(new Rectangle(middle, Place.Y + Place.Height / 4, painter.LineWidth, Place.Height / 2), Theme.Current.Border);
        }
    }
}
