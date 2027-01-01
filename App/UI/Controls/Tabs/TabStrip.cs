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

    /// <summary>Number of pinned tabs, which are the first ones.</summary>
    public int PinnedCount { get; set; }

    /// <summary>Tab that follows the pointer, or null.</summary>
    public TabButton? Dragged { get; private set; }

    /// <summary>Index of <see cref="Dragged"/> among the tabs of the current build, or -1 for none.</summary>
    public int DraggedIndex { get; private set; } = -1;

    /// <summary>Index that <see cref="Dragged"/> gets with the release. The others make room there.</summary>
    public int DropIndex { get; private set; }

    /// <summary>X of the pointer at the last press on a tab in pixels of the window. Null after a press of another button than the left one, or on a pinned tab.</summary>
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
        var canDrag = input.Button == MouseButton.Left && !tab.Tab!.IsPinned;
        PressedX = canDrag ? input.Position.X : null;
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

    /// <summary>
    /// Moves the dragged tab to the pointer, or ends the drag when that tab is gone.
    /// Scrolls by one tab after another while the pointer is beyond the end of the bar.
    /// </summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="tabs">Tabs of the new build.</param>
    public void UpdateDrag(Ui ui, IReadOnlyList<ITabItem> tabs)
    {
        DraggedIndex = FindDragged(tabs);

        if (Dragged == null)
        {
            return;
        }

        if (DraggedIndex < 0)
        {
            EndDrag();
            return;
        }

        var wantedLeft = DragX - GrabbedAt;
        var start = ContentPlace.Left;
        var lowest = Math.Max(start, start - Offset + (int)Math.Round(PinnedCount * Step));
        var lastTabLeft = start + (int)Math.Round((tabs.Count - 1) * Step);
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
        DropIndex = Math.Clamp((int)Math.Round((DraggedLeft - start + Offset) / Step), PinnedCount, tabs.Count - 1);
    }

    /// <summary>Finds the index of <see cref="Dragged"/>, or returns -1 when nothing is dragged or the tab is gone.</summary>
    private int FindDragged(IReadOnlyList<ITabItem> tabs)
    {
        if (Dragged is not { IsHeld: true, Tab: { } dragged })
        {
            return -1;
        }

        for (var i = 0; i < tabs.Count; i++)
        {
            if (tabs[i] == dragged)
            {
                return i;
            }
        }

        return -1;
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
        var tabs = Bar.Parts;
        var gap = Scale.ToPixels(Gap);
        var padding = Place.Width - ContentPlace.Width;

        Step = (double)(contentWidth - padding + gap) / tabs.Count;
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
    public override void Animate(Ui ui) => Pictures.Animate(ui, Bar.Place, Bar.Parts, Scale.ToPixels(Gap), Bar.PlusButton!.Place.Left, Dragged, DraggedLeft);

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

            painter.TabSeparator(Place, tabs[i - 1].Place.Right, tabs[i].Place.Left);
        }
    }
}
