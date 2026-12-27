using System.Drawing;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Core;

/// <summary>Container that scrolls vertically, with a scrollbar at the right while the content is too high.</summary>
internal class ScrollArea : Control
{
    /// <summary>Width of the thumb in pixels at 100% scale.</summary>
    private const int ThumbWidth = 6;

    /// <summary>Smallest height of the thumb in pixels at 100% scale.</summary>
    private const int SmallestThumbHeight = 24;

    /// <summary>Duration of a transition to another position.</summary>
    private static readonly TimeSpan TransitionTime = TimeSpan.FromMilliseconds(120);

    private Scale Scale;

    /// <summary>Time of the current build.</summary>
    private TimeSpan Time;

    /// <summary>Whether far moves are transitions, see <see cref="InputSettings.RunsTransitions"/>.</summary>
    private bool RunsTransitions;

    /// <summary>Height of a line of text in pixels.</summary>
    private int LineHeight;

    /// <summary>Height of the content in pixels, from the last layout.</summary>
    private int ContentHeight;

    /// <summary>Final distance in pixels that the content is scrolled down. Small steps of a wheel add up to whole pixels.</summary>
    private double Offset;

    /// <summary>Distance in pixels that the last layout moved the content up. Between <see cref="TransitionStart"/> and <see cref="Offset"/> during a transition.</summary>
    private int ShownOffset;

    /// <summary>Value of <see cref="ShownOffset"/> at the start of the transition.</summary>
    private int TransitionStart;

    /// <summary>Time at which the transition ends, or in the past without one.</summary>
    private TimeSpan TransitionEnd = TimeSpan.MinValue;

    /// <summary>Y of the last press on the scrollbar, in pixels of the window.</summary>
    private int PressedY;

    /// <summary>Y of the pointer after that press, in pixels of the window.</summary>
    private int PointerY;

    /// <summary>Distance in pixels from the top of the thumb to the pointer, or null unless the thumb is held.</summary>
    private int? GrabbedAt;

    /// <summary>Value of <see cref="Offset"/> at the press on the thumb.</summary>
    private double GrabbedOffset;

    /// <summary>Direction of a held press on the track, -1 for up and 1 for down, or 0 without one.</summary>
    private int PageDirection;

    /// <summary>Time of the next page while the track is held.</summary>
    private TimeSpan NextPage;

    /// <summary>Largest distance in pixels that the content scrolls, or 0 when everything fits.</summary>
    public int ScrollRange => Math.Max(ContentHeight - ContentPlace.Height, 0);

    /// <summary>Distance in pixels that the content is scrolled down, at the end of a transition.</summary>
    public int ScrollPosition => (int)Math.Round(Offset);

    /// <summary>Pixels that the content still moves down until the end of a transition, negative for up.</summary>
    public int RemainingMove => ShownOffset - ScrollPosition;

    /// <summary>Whether the content doesn't fit, so that the wheel and keys scroll.</summary>
    public bool CanScroll => ScrollRange > 0;

    /// <summary>Place of the scrollbar, which is empty when everything fits.</summary>
    private Rectangle Scrollbar
    {
        get
        {
            var width = CanScroll ? Scale.ToPixels(Theme.ScrollbarWidth) : 0;
            return new Rectangle(ContentPlace.Right, ContentPlace.Top, width, ContentPlace.Height);
        }
    }

    /// <summary>Corner radius of the track, in pixels at 100% scale.</summary>
    protected virtual int TrackRadius => 0;

    public override bool TakesFocus => CanScroll;

    public override bool TakesFocusOnPress => false;

    public override Rectangle PointerPlace => Scrollbar;

    public override PointerShape PointerShape => PointerShape.Arrow;

    public override bool DragsOutside => true;

    /// <summary>Follows the scale, repeats a held press on the track, and requests the frames of a transition. Call in each build.</summary>
    public void Update(Ui ui)
    {
        if (Scale != ui.Scale)
        {
            // Keep the content in place on a display with another scale
            Offset = Scale.Factor == 0 ? 0 : Offset * ui.Scale.Factor / Scale.Factor;
            TransitionEnd = TimeSpan.MinValue;
            Scale = ui.Scale;
        }

        Time = ui.Time;
        RunsTransitions = ui.InputSettings.RunsTransitions;
        LineHeight = ui.Fonts.GetLineHeight(Scale.ToFontPixels(Theme.GetFontSize(TextSize.Normal)));

        if (!IsHeld || !CanScroll)
        {
            PageDirection = 0;
        }

        if (PageDirection != 0 && Time >= NextPage)
        {
            NextPage = Time + ui.InputSettings.RepeatInterval;
            ScrollPageToPointer();
        }

        if (PageDirection != 0)
        {
            ui.WakeAt(NextPage);
        }

        if (Time < TransitionEnd)
        {
            ui.WakeAt(Time);
        }
    }

    /// <summary>Scrolls to the start at once, for other content.</summary>
    public void Reset() => ScrollTo(0, isSmooth: false);

    public override int ScrollContent(int contentHeight)
    {
        ContentHeight = contentHeight;
        Offset = Math.Clamp(Offset, 0, ScrollRange);
        ShownOffset = Math.Clamp(GetShownOffset(), 0, ScrollRange);
        return ShownOffset;
    }

    /// <summary>Gets the distance in pixels for the current time. A transition begins fast and ends slowly.</summary>
    private int GetShownOffset()
    {
        if (Time >= TransitionEnd)
        {
            return ScrollPosition;
        }

        var rest = (TransitionEnd - Time) / TransitionTime;
        return (int)Math.Round(Offset + (TransitionStart - Offset) * rest * rest * rest);
    }

    private void ScrollTo(double offset, bool isSmooth)
    {
        Offset = Math.Clamp(offset, 0, ScrollRange);
        TransitionStart = ShownOffset;
        TransitionEnd = isSmooth && RunsTransitions ? Time + TransitionTime : TimeSpan.MinValue;
    }

    /// <summary>Scrolls as little as possible to show a place, with some space around. A place that is too high shows from the top.</summary>
    /// <param name="place">Place in pixels of the window, from the last layout.</param>
    /// <param name="isSmooth">Whether to scroll in a transition.</param>
    /// <returns>Place at the end of the transition.</returns>
    public Rectangle ScrollIntoView(Rectangle place, bool isSmooth)
    {
        var space = Scale.ToPixels(Theme.Spacing);
        var top = place.Top - ContentPlace.Top + ShownOffset;
        var lowest = top + place.Height + space - ContentPlace.Height;
        var offset = Math.Clamp(Math.Min(Math.Max(Offset, lowest), top - space), 0, ScrollRange);

        if (offset != Offset)
        {
            ScrollTo(offset, isSmooth);
        }

        return place with { Y = place.Y + RemainingMove };
    }

    /// <summary>Gets the part of the scrollbar that the thumb takes.</summary>
    /// <param name="offset">Distance in pixels that the content is scrolled down.</param>
    private Rectangle GetThumb(double offset)
    {
        var bar = Scrollbar;
        var visibleHeight = (int)((long)bar.Height * bar.Height / ContentHeight);
        var height = Math.Min(Math.Max(visibleHeight, Scale.ToPixels(SmallestThumbHeight)), bar.Height);
        var top = (int)Math.Round((bar.Height - height) * offset / ScrollRange);

        return new Rectangle(bar.X, bar.Y + top, bar.Width, height);
    }

    public override bool OnInput(Ui ui, in InputEvent input)
    {
        // The last build can be long ago
        Time = ui.Time;

        var isSideways = input.Wheel.Y == 0 || (input.Modifiers & KeyModifiers.Shift) != 0;

        switch (input.Kind)
        {
            case InputKind.WheelTurned when !IsHeld && !isSideways:
                Turn(input.Wheel.Y, ui.InputSettings.WheelLines);
                return true;

            case InputKind.KeyPressed when CanScroll && input.Modifiers == KeyModifiers.None:
                return PressKey(input.Key);

            case InputKind.ButtonPressed:
                NextPage = Time + ui.InputSettings.RepeatDelay;
                return Press(input.Position);

            case InputKind.PointerMoved:
                PointerY = input.Position.Y;
                Drag();
                return true;

            default:
                return false;
        }
    }

    /// <summary>Scrolls by the lines of the system for each notch. Parts of a notch scroll at once, because a touchpad sends many of them.</summary>
    /// <param name="notches">Notches that the wheel turned, positive for up.</param>
    /// <param name="lines">Lines of a notch, or null for a page.</param>
    private void Turn(float notches, int? lines)
    {
        var step = lines * LineHeight ?? ContentPlace.Height;
        ScrollTo(Offset - (double)notches * step, isSmooth: float.IsInteger(notches));
    }

    private bool PressKey(Key key)
    {
        switch (key)
        {
            case Key.Up:
                ScrollTo(Offset - LineHeight, isSmooth: false);
                return true;

            case Key.Down:
                ScrollTo(Offset + LineHeight, isSmooth: false);
                return true;

            case Key.PageUp:
                ScrollTo(Offset - ContentPlace.Height, isSmooth: true);
                return true;

            case Key.PageDown:
                ScrollTo(Offset + ContentPlace.Height, isSmooth: true);
                return true;

            case Key.Home:
                ScrollTo(0, isSmooth: true);
                return true;

            case Key.End:
                ScrollTo(ScrollRange, isSmooth: true);
                return true;

            default:
                return false;
        }
    }

    public override bool OnAction(Ui ui, ControlAction action, string? value)
    {
        Key? key = action switch
        {
            ControlAction.LineUp => Key.Up,
            ControlAction.LineDown => Key.Down,
            ControlAction.PageUp => Key.PageUp,
            ControlAction.PageDown => Key.PageDown,
            _ => null,
        };

        if (key == null)
        {
            return false;
        }

        var position = ScrollPosition;
        PressKey(key.Value);
        return ScrollPosition != position;
    }

    /// <summary>Grabs the thumb, or scrolls by a page beside the thumb.</summary>
    /// <returns>False beside the scrollbar, where a press only ends the last drag.</returns>
    private bool Press(Point position)
    {
        GrabbedAt = null;
        PageDirection = 0;

        if (!Scrollbar.Contains(position))
        {
            return false;
        }

        var y = position.Y;
        var thumb = GetThumb(ShownOffset);
        PressedY = y;
        PointerY = y;

        if (y >= thumb.Top && y < thumb.Bottom)
        {
            // Ends a transition, so that the thumb stays below the pointer
            ScrollTo(ShownOffset, isSmooth: false);
            GrabbedAt = y - thumb.Top;
            GrabbedOffset = Offset;
            return true;
        }

        PageDirection = y < thumb.Top ? -1 : 1;
        ScrollPageToPointer();
        return true;
    }

    /// <summary>Scrolls by a page in the direction of the press, unless the thumb has reached the pointer.</summary>
    private void ScrollPageToPointer()
    {
        var thumb = GetThumb(Offset);
        var isReached = PageDirection < 0 ? thumb.Top <= PointerY : thumb.Bottom > PointerY;

        if (isReached)
        {
            PageDirection = 0;
            return;
        }

        ScrollTo(Offset + PageDirection * ContentPlace.Height, isSmooth: true);
    }

    /// <summary>Moves a held thumb with the pointer.</summary>
    private void Drag()
    {
        if (GrabbedAt == null || !CanScroll)
        {
            return;
        }

        var bar = Scrollbar;
        var freeHeight = bar.Height - GetThumb(Offset).Height;

        // Back at the start, restore the exact offset. A pixel of the thumb can be many pixels of the content.
        if (PointerY == PressedY || freeHeight == 0)
        {
            ScrollTo(GrabbedOffset, isSmooth: false);
            return;
        }

        var top = PointerY - GrabbedAt.Value - bar.Top;
        ScrollTo((double)top / freeHeight * ScrollRange, isSmooth: false);
    }

    public override void Draw(Painter painter)
    {
        if (!CanScroll)
        {
            return;
        }

        var thumb = GetThumb(ShownOffset);
        var width = Scale.ToPixels(ThumbWidth);

        painter.Box(Scrollbar, Theme.Current.ScrollTrack, TrackRadius);
        painter.Box(thumb with { X = thumb.X + (thumb.Width - width) / 2, Width = width }, Theme.Current.ScrollThumb, ThumbWidth);

        if (Look.HasFocusRing)
        {
            painter.Border(Place, Theme.Current.Contrast);
        }
    }
}
