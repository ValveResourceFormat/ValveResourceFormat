using System.Drawing;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Core;

/// <summary>Container that scrolls vertically, with a scrollbar at the right while the content is too high.</summary>
internal class ScrollArea : Control
{
    /// <summary>Scale of the last build, which the offset of <see cref="Scrollbar"/> belongs to.</summary>
    private Scale LastScale;

    /// <summary>Height of a line of text in pixels.</summary>
    protected int LineHeight { get; private set; }

    /// <summary>Distance in pixels that Up and Down scroll.</summary>
    protected virtual int KeyDistance => LineHeight;

    /// <summary>Position in pixels. Small steps of a wheel add up to whole pixels.</summary>
    protected Scrollbar Scrollbar { get; } = new(isHorizontal: false, stopsAtUnits: false);

    /// <summary>Distance in pixels that the last layout moved the content up.</summary>
    protected int ShownOffset => (int)Math.Round(Scrollbar.ShownOffset);

    /// <summary>Height of the whole content in the last layout, in pixels.</summary>
    public double ContentHeight => Scrollbar.ContentSize;

    /// <summary>Largest distance in pixels that the content scrolls, or 0 when everything fits.</summary>
    public override int ScrollRange => (int)Scrollbar.Range;

    /// <summary>Distance in pixels that the content is scrolled down, at the end of a motion.</summary>
    public override int ScrollPosition => (int)Math.Round(Scrollbar.Offset);

    /// <summary>Pixels that the content still moves down until the end of a motion, negative for up.</summary>
    public int RemainingMove => ShownOffset - ScrollPosition;

    /// <summary>Whether the content doesn't fit, so that the wheel and keys scroll.</summary>
    public bool CanScroll => Scrollbar.CanScroll;

    public override bool TakesFocus => CanScroll;

    public override bool TakesFocusAt(Point position) => false;

    public override bool TakesWheel => CanScroll;

    public override Rectangle PointerPlace => Scrollbar.Place;

    public override bool IsInteractive => true;

    public override bool DragsOutside => true;

    /// <summary>Follows the scale, repeats a held press on the track, and requests the frames of a motion. Call in each build.</summary>
    public void Update(Ui ui)
    {
        if (LastScale != Scale)
        {
            // Keep the content in place on a display with another scale
            var factor = LastScale.Factor == 0 ? 0 : (double)Scale.Factor / LastScale.Factor;
            Scrollbar.SetOffset(Scrollbar.Offset * factor);
            LastScale = Scale;
        }

        Scrollbar.KeepsOffset = false;
        Scrollbar.ThumbChange = 0;
        LineHeight = ui.Fonts.GetLineHeight(Scale.ToFontPixels(TextSize.Normal));
        Scrollbar.Update(ui, IsHeld);
    }

    /// <summary>Keeps the content in place while its height changes in a transition. Call in each build of the transition, after <see cref="Update"/>.</summary>
    /// <param name="thumbChange">Height in pixels to add to <see cref="Scrollbar.ThumbChange"/>.</param>
    public void KeepOffset(double thumbChange = 0)
    {
        Scrollbar.KeepsOffset = true;
        Scrollbar.ThumbChange += thumbChange;
    }

    /// <summary>Scrolls to the start at once, for other content.</summary>
    public void Reset() => Scrollbar.ScrollTo(0);

    public override int ScrollContent(int contentHeight)
    {
        // Without a width when the layout has left no space for the bar
        var width = Math.Min(Scale.ToPixels(Theme.ScrollbarWidth), Place.Right - ContentPlace.Right);
        var place = new Rectangle(ContentPlace.Right, ContentPlace.Top, width, ContentPlace.Height);
        Scrollbar.SetSizes(contentHeight, ContentPlace.Height, unitSize: 1, place);
        Scrollbar.Show();
        return ShownOffset;
    }

    /// <summary>Scrolls as little as possible to show a place, with some space around where both fit. A place that is too high shows from the top.</summary>
    /// <inheritdoc cref="ScrollIntoView(Ui, Rectangle, int, bool)"/>
    public virtual Rectangle ScrollIntoView(Ui ui, Rectangle place, bool isSmooth)
    {
        var freeHeight = Math.Max(ContentPlace.Height - place.Height, 0);
        var space = Math.Min(Scale.ToPixels(Theme.Spacing), freeHeight / 2);
        return ScrollIntoView(ui, place, space, isSmooth);
    }

    /// <summary>Scrolls as little as possible to show a place. A place that is too high shows from the top.</summary>
    /// <param name="ui">Builder of the window.</param>
    /// <param name="place">Place in pixels of the window, from the last layout.</param>
    /// <param name="space">Space above and below the place in pixels.</param>
    /// <param name="isSmooth">Whether to scroll in a motion.</param>
    /// <returns>Place at the end of the motion.</returns>
    protected Rectangle ScrollIntoView(Ui ui, Rectangle place, int space, bool isSmooth)
    {
        var top = place.Top - ContentPlace.Top + ShownOffset;
        var lowest = top + place.Height + space - ContentPlace.Height;
        var offset = Math.Clamp(Math.Min(Math.Max(Scrollbar.Offset, lowest), top - space), 0, Scrollbar.Range);

        if (offset != Scrollbar.Offset)
        {
            Scrollbar.MoveTo(ui, offset, isSmooth);
        }

        return place with { Y = place.Y + RemainingMove };
    }

    /// <summary>Scrolls until a place is at the top, or until the end of the content. Leaves <see cref="Theme.LargeSpacing"/> above.</summary>
    /// <param name="ui">Builder of the window.</param>
    /// <param name="place">Place in pixels of the window, from the last layout.</param>
    /// <param name="isSmooth">Whether to scroll in a motion.</param>
    /// <returns>Place at the end of the motion.</returns>
    public Rectangle ScrollToTop(Ui ui, Rectangle place, bool isSmooth)
    {
        var offset = place.Top - ContentPlace.Top + ShownOffset - Scale.ToPixels(Theme.LargeSpacing);
        Scrollbar.MoveTo(ui, offset, isSmooth);
        return place with { Y = place.Y + RemainingMove };
    }

    public override bool OnInput(Ui ui, in InputEvent input)
    {
        var isSideways = input.Wheel.Y == 0 || (input.Modifiers & KeyModifiers.Shift) != 0;

        switch (input.Kind)
        {
            case InputKind.WheelTurned when !IsHeld && !isSideways:
                Scrollbar.Turn(ui, -input.Wheel.Y);
                return false;

            case InputKind.KeyPressed when CanScroll && input.Modifiers == KeyModifiers.None:
                return ScrollByKey(ui, input.Key);

            case InputKind.ButtonPressed:
                return Scrollbar.Press(ui, input.Position);

            case InputKind.PointerMoved:
                Scrollbar.Drag(input.Position);
                return false;

            default:
                return false;
        }
    }

    /// <summary>Scrolls by a line, a page or to an end.</summary>
    /// <returns>Whether the key scrolls.</returns>
    protected bool ScrollByKey(Ui ui, Key key) => Scrollbar.PressKey(ui, key, KeyDistance);

    public override bool OnAction(Ui ui, ControlAction action, string? value) => Scrollbar.Act(ui, action, KeyDistance);

    public override void Draw(Painter painter)
    {
        DrawScrollbar(painter);

        if (CanScroll && Look.HasFocusRing)
        {
            painter.Border(Place, Theme.Current.FocusedFrameLine);
        }
    }

    protected void DrawScrollbar(Painter painter) => Scrollbar.Draw(painter, isHovered: Look.State == ControlState.Hovered);
}
