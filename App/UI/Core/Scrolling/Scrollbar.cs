using System.Drawing;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Core;

/// <summary>
/// Scroll position of a control in one direction, with the scrollbar that shows and changes the position.
/// Offsets and sizes are in any unit that the control uses for the content, such as pixels or lines.
/// </summary>
/// <param name="isHorizontal">Whether the content scrolls sideways.</param>
/// <param name="stopsAtUnits">Whether the content stops at whole units, or at the end. A touchpad still scrolls by parts of a unit.</param>
internal sealed class Scrollbar(bool isHorizontal, bool stopsAtUnits)
{
    /// <summary>Width of the thumb in pixels at 100% scale.</summary>
    private const int ThumbWidth = 6;

    /// <summary>Width of the held thumb in pixels at 100% scale.</summary>
    private const int HeldThumbWidth = 10;

    /// <summary>Smallest length of the thumb in pixels at 100% scale.</summary>
    private const int SmallestThumbLength = 24;

    /// <summary>Distance that a notch of the wheel scrolls for each line of the system setting, in pixels at 100% scale. The usual 3 lines scroll 100 pixels.</summary>
    private const double WheelLineSize = 100 / 3d;

    /// <summary>Largest part of the visible size that these lines scroll, so that some of the content stays in view.</summary>
    private const double LargestNotch = 0.875;

    /// <summary>Seconds that the target of <see cref="ScrollOn"/> is ahead at the wanted speed. The motion takes about a tenth of a second to begin and to end then.</summary>
    private const double LeadTime = 0.06;

    private Scale Scale;

    /// <summary>Time of the current build.</summary>
    private TimeSpan Time;

    /// <summary>Pointer position in pixels of the window, or null.</summary>
    private Point? Pointer;

    /// <summary>Size of the whole content.</summary>
    public double ContentSize { get; private set; }

    /// <summary>Size of the visible part of the content.</summary>
    private double VisibleSize;

    /// <summary>Size of a unit of the content in pixels.</summary>
    private double UnitSize;

    /// <summary>Motion of <see cref="ShownOffset"/> to <see cref="Offset"/>.</summary>
    private ScrollMotion Motion;

    /// <summary>Pointer position along the bar at the last press, in pixels of the window.</summary>
    private int PressedAt;

    /// <summary>Pointer position along the bar after that press, in pixels of the window.</summary>
    private int PointerAt;

    /// <summary>Distance in pixels from the start of the thumb to the pointer, or null unless the thumb is held.</summary>
    private int? GrabbedAt;

    /// <summary>Value of <see cref="Offset"/> at the press on the thumb.</summary>
    private double GrabbedOffset;

    /// <summary>Direction of a held press on the track: -1 to the start, 1 to the end, 0 without a press.</summary>
    private int PageDirection;

    /// <summary>Time of the next page while the track is held.</summary>
    private TimeSpan NextPage;

    /// <summary>Place in pixels of the window, which is empty when everything fits.</summary>
    public Rectangle Place { get; private set; }

    /// <summary>Final distance that the content is scrolled.</summary>
    public double Offset => KeepsOffset ? Math.Min(Motion.Target, Range) : Motion.Target;

    /// <summary>
    /// Whether the height of the content changes in a transition. The motion then keeps a target beyond the <see cref="Range"/>.
    /// The end of the content moves with the height, and comes back when the change is undone.
    /// </summary>
    public bool KeepsOffset { get; set; }

    /// <summary>Distance from the end of the content in the picture to the one that the thumb shows during a transition.</summary>
    public double ThumbChange { get; set; }

    /// <summary>Value from the last <see cref="Show"/>.</summary>
    private double SizeChange;

    /// <summary>Distance that the last painted frame has scrolled the content, which differs from <see cref="Offset"/> during a motion.</summary>
    public double ShownOffset { get; private set; }

    /// <summary>Largest value of <see cref="Offset"/>, or 0 when everything fits.</summary>
    public double Range => Math.Max(ContentSize - VisibleSize, 0);

    public bool CanScroll => Range > 0;

    /// <summary>Distance that a press on the track scrolls. Leaves out a unit that is cut, which would never show completely.</summary>
    private double PageSize => stopsAtUnits ? Math.Max(Math.Floor(VisibleSize), 1) : VisibleSize;

    /// <summary>Part of <see cref="Place"/> in which the thumb moves, with space at both ends.</summary>
    private Rectangle Track
    {
        get
        {
            var space = Scale.ToPixels(Theme.SmallSpacing);
            var length = Math.Max(GetLength(Place) - space * 2, 0);
            return CreatePart(GetStart(Place) + space, length);
        }
    }

    /// <summary>Repeats a held press on the track, and requests the frames of a motion. Call in each build.</summary>
    /// <param name="ui">Builder of the window.</param>
    /// <param name="isHeld">Whether a mouse button is held since a press on the bar.</param>
    public void Update(Ui ui, bool isHeld)
    {
        Scale = ui.Scale;
        Time = ui.Time;
        Pointer = ui.Pointer;

        if (!isHeld)
        {
            GrabbedAt = null;
        }

        if (!isHeld || !CanScroll)
        {
            PageDirection = 0;
        }

        if (PageDirection != 0 && Time >= NextPage)
        {
            NextPage = Time + ui.InputSettings.RepeatInterval;
            ScrollPageToPointer(ui);
        }

        if (PageDirection != 0)
        {
            ui.WakeAt(NextPage);
        }

        if (Motion.IsMoving(Time))
        {
            ui.WakeAt(Time);
        }
    }

    /// <summary>Sets the sizes after a layout, and limits <see cref="Offset"/> to the content.</summary>
    /// <param name="contentSize">Size of the whole content.</param>
    /// <param name="visibleSize">Size of the visible part of the content.</param>
    /// <param name="unitSize">Size of a unit of the content in pixels.</param>
    /// <param name="place">Place for the bar in pixels of the window, which stays empty when everything fits.</param>
    public void SetSizes(double contentSize, double visibleSize, double unitSize, Rectangle place)
    {
        ContentSize = contentSize;
        VisibleSize = visibleSize;
        UnitSize = unitSize;
        Place = CanScroll ? place : Rectangle.Empty;

        if (!KeepsOffset)
        {
            Motion = Motion with { Target = Math.Clamp(Offset, 0, Range) };
        }
    }

    /// <summary>Updates <see cref="ShownOffset"/> for the frame that is painted next.</summary>
    /// <param name="sizeChange">Distance from the final end of the content to the one that the frame shows, negative for a shorter content.</param>
    public void Show(double sizeChange = 0)
    {
        SizeChange = sizeChange;
        ShownOffset = Math.Clamp(Motion.GetPosition(Time), 0, Math.Max(ContentSize + sizeChange - VisibleSize, 0));
    }

    /// <summary>Sets the offset at once after the size of the content has changed. The next <see cref="SetSizes"/> limits it.</summary>
    public void SetOffset(double offset) => Motion = new ScrollMotion { Target = offset };

    /// <summary>Follows content that has moved, without an end of the motion. The next <see cref="SetSizes"/> limits the offset.</summary>
    /// <param name="distance">Distance that the content has moved, negative to the start.</param>
    public void Follow(double distance)
    {
        Motion = Motion with { Target = Offset + distance };
        GrabbedOffset += distance;
    }

    /// <summary>Scrolls at once, and ends the motion.</summary>
    /// <param name="offset">New value of <see cref="Offset"/>, which is limited to the content.</param>
    public void ScrollTo(double offset) => SetOffset(Math.Clamp(offset, 0, Range));

    /// <summary>Scrolls in a motion, which goes on with the current speed. Scrolls at once while the system or the user turns transitions off.</summary>
    /// <param name="ui">Builder of the window.</param>
    /// <param name="offset">New value of <see cref="Offset"/>, which is limited to the content.</param>
    /// <param name="isSmooth">Whether to scroll in a motion. False scrolls at once.</param>
    public void MoveTo(Ui ui, double offset, bool isSmooth = true)
    {
        if (!isSmooth || !ui.InputSettings.RunsTransitions)
        {
            ScrollTo(offset);
            return;
        }

        StartMotion(ui, Motion.MoveTo(Math.Clamp(offset, 0, Range), ui.Time, UnitSize / Scale.Factor));
    }

    /// <summary>
    /// Scrolls on in a motion that comes close to a speed. Call in each frame, and the motion ends softly after the last call.
    /// Also moves while transitions are turned off, because the control scrolls for as long as the user wants.
    /// </summary>
    /// <param name="ui">Builder of the window.</param>
    /// <param name="speed">Pixels per second, negative to the start of the content.</param>
    public void ScrollOn(Ui ui, double speed)
    {
        var unitsPerSecond = speed / UnitSize;

        // The content goes on to the target after the last call. Keep half of the shown part in view there.
        var leadTime = Math.Min(LeadTime, VisibleSize / 2 / Math.Abs(unitsPerSecond));
        var target = Math.Clamp(Motion.GetPosition(ui.Time) + unitsPerSecond * leadTime, 0, Range);

        // Keep the target of a faster motion, because a closer one would stop the content at once
        if (Math.Sign(target - Offset) == Math.Sign(speed))
        {
            StartMotion(ui, Motion.MoveTo(target, ui.Time, UnitSize / Scale.Factor, leadTime * ScrollMotion.SteadyLength));
        }
    }

    private void StartMotion(Ui ui, ScrollMotion motion)
    {
        // The last build can be long ago
        Time = ui.Time;
        Motion = motion;
        ui.WakeAt(Time);
    }

    /// <summary>Scrolls in a motion to an offset, or to the closest whole unit for a bar that stops there.</summary>
    /// <param name="ui">Builder of the window.</param>
    /// <param name="offset">New value of <see cref="Offset"/>, which is limited to the content.</param>
    public void MoveToStop(Ui ui, double offset) => MoveTo(ui, GetStop(offset));

    /// <summary>Gets the closest whole unit for a bar that stops there, or the same offset.</summary>
    private double GetStop(double offset)
    {
        // The end is no whole unit when the first visible one is cut
        return stopsAtUnits && offset < Range ? Math.Round(offset) : offset;
    }

    /// <summary>Scrolls by the lines of the system for each notch. Parts of a notch scroll at once, because a touchpad sends many of them.</summary>
    /// <param name="ui">Builder of the window.</param>
    /// <param name="notches">Notches that the wheel turned, positive to the end of the content.</param>
    public void Turn(Ui ui, float notches)
    {
        var offset = Offset + notches * GetNotchSize(ui.InputSettings.WheelLines);

        // At once, the picture of a transition would jump to the final range
        if (KeepsOffset || float.IsInteger(notches))
        {
            MoveToStop(ui, offset);
        }
        else
        {
            ScrollTo(offset);
        }
    }

    /// <summary>Scrolls a horizontal bar by the wheel. Shift turns down into right.</summary>
    public void TurnSideways(Ui ui, in InputEvent input)
    {
        var right = input.Wheel.X;

        if (input.Modifiers.HasFlag(KeyModifiers.Shift))
        {
            right -= input.Wheel.Y;
        }

        if (right != 0)
        {
            Turn(ui, right);
        }
    }

    /// <summary>Gets the distance that a notch of the wheel scrolls.</summary>
    /// <param name="lines">Value of <see cref="InputSettings.WheelLines"/>.</param>
    private double GetNotchSize(int? lines)
    {
        if (lines == null)
        {
            return PageSize;
        }

        var size = lines.Value * WheelLineSize * Scale.Factor / UnitSize;
        var largest = VisibleSize * LargestNotch;

        if (!stopsAtUnits || lines == 0)
        {
            return Math.Min(size, largest);
        }

        // At least one unit, or a notch would do nothing in a low area or with a large font
        return Math.Max(Math.Min(Math.Round(size), Math.Floor(largest)), 1);
    }

    /// <summary>Grabs the thumb, or scrolls by a page beside the thumb.</summary>
    /// <returns>Whether the position is on the bar.</returns>
    public bool Press(Ui ui, Point position)
    {
        GrabbedAt = null;
        PageDirection = 0;

        if (!Place.Contains(position))
        {
            return false;
        }

        Time = ui.Time;
        NextPage = Time + ui.InputSettings.RepeatDelay;

        var at = GetAlong(position);
        var thumb = GetThumb(ShownOffset, ContentSize);
        PressedAt = at;
        PointerAt = at;

        if (at >= GetStart(thumb) && at < GetEnd(thumb))
        {
            // Ends a motion, so that the thumb stays below the pointer
            ScrollTo(ShownOffset);
            GrabbedAt = at - GetStart(thumb);
            GrabbedOffset = Offset;
            return true;
        }

        PageDirection = at < GetStart(thumb) ? -1 : 1;
        ScrollPageToPointer(ui);
        return true;
    }

    /// <summary>Scrolls by a page in the direction of the press, unless the thumb has reached the pointer.</summary>
    private void ScrollPageToPointer(Ui ui)
    {
        var thumb = GetThumb(Offset, ContentSize);
        var isReached = PageDirection < 0 ? GetStart(thumb) <= PointerAt : GetEnd(thumb) > PointerAt;

        if (isReached)
        {
            PageDirection = 0;
            return;
        }

        MoveByPage(ui, PageDirection);
    }

    /// <summary>Scrolls by the visible part of the content. A unit that is cut shows completely after that.</summary>
    /// <param name="ui">Builder of the window.</param>
    /// <param name="direction">-1 to the start, 1 to the end.</param>
    public void MoveByPage(Ui ui, int direction)
    {
        var offset = Offset;

        if (stopsAtUnits)
        {
            offset = direction < 0 ? Math.Ceiling(offset) : Math.Floor(offset);
        }

        MoveTo(ui, offset + direction * PageSize);
    }

    /// <summary>Scrolls by a step, by a page or to an end.</summary>
    /// <param name="ui">Builder of the window.</param>
    /// <param name="key">Pressed key.</param>
    /// <param name="step">Distance that Up and Down scroll.</param>
    /// <returns>Whether the key scrolls.</returns>
    public bool PressKey(Ui ui, Key key, double step)
    {
        switch (key)
        {
            case Key.Up:
                MoveToStop(ui, Offset - step);
                return true;

            case Key.Down:
                MoveToStop(ui, Offset + step);
                return true;

            case Key.PageUp:
                MoveByPage(ui, -1);
                return true;

            case Key.PageDown:
                MoveByPage(ui, 1);
                return true;

            case Key.Home:
                MoveTo(ui, 0);
                return true;

            case Key.End:
                MoveTo(ui, Range);
                return true;

            default:
                return false;
        }
    }

    /// <summary>Scrolls for an action of automation.</summary>
    /// <param name="ui">Builder of the window.</param>
    /// <param name="action">Action to perform.</param>
    /// <param name="step">Distance of <see cref="ControlAction.LineUp"/> and <see cref="ControlAction.LineDown"/>.</param>
    /// <returns>Whether the action has changed the offset.</returns>
    public bool Act(Ui ui, ControlAction action, double step)
    {
        Key? key = action switch
        {
            ControlAction.LineUp => Key.Up,
            ControlAction.LineDown => Key.Down,
            ControlAction.PageUp => Key.PageUp,
            ControlAction.PageDown => Key.PageDown,
            _ => null,
        };

        var offset = Offset;
        return key != null && PressKey(ui, key.Value, step) && Offset != offset;
    }

    /// <summary>Moves a held thumb with the pointer.</summary>
    public void Drag(Point position)
    {
        PointerAt = GetAlong(position);

        if (GrabbedAt == null || !CanScroll)
        {
            return;
        }

        var track = Track;
        var freeLength = GetLength(track) - GetLength(GetThumb(Offset, ContentSize));

        // Back at the start, restore the exact offset. A pixel of the thumb can be many pixels of the content.
        if (PointerAt == PressedAt || freeLength == 0)
        {
            ScrollTo(GrabbedOffset);
            return;
        }

        var start = PointerAt - GrabbedAt.Value - GetStart(track);
        ScrollTo(GetStop((double)start / freeLength * Range));
    }

    /// <summary>Gets the part of <see cref="Track"/> that the thumb takes.</summary>
    /// <param name="offset">Distance that the content is scrolled.</param>
    /// <param name="contentSize">Size of the content, larger than the visible part.</param>
    private Rectangle GetThumb(double offset, double contentSize)
    {
        var track = Track;
        var trackLength = GetLength(track);
        var visibleLength = (int)(trackLength * VisibleSize / contentSize);
        var length = Math.Min(Math.Max(visibleLength, Scale.ToPixels(SmallestThumbLength)), trackLength);

        // During a transition, the content can be scrolled beyond the range of this size
        var start = (int)Math.Round((trackLength - length) * Math.Min(offset / (contentSize - VisibleSize), 1));

        return CreatePart(GetStart(track) + start, length);
    }

    /// <param name="painter">Painter of the control.</param>
    /// <param name="isHovered">Whether the pointer can press the bar.</param>
    public void Draw(Painter painter, bool isHovered)
    {
        var thumbSize = ContentSize + SizeChange + ThumbChange;

        // The place is empty while a group closes that leaves no scrollbar, and the content fits when a tree begins to open
        if (!Place.HasArea() || thumbSize <= VisibleSize)
        {
            return;
        }

        var theme = Theme.Current;
        var thumb = GetThumb(ShownOffset, thumbSize);
        var color = theme.ScrollThumb;
        var width = Scale.ToPixels(ThumbWidth);

        if (GrabbedAt != null)
        {
            color = theme.HeldScrollThumb;
            width = Scale.ToPixels(HeldThumbWidth);
        }
        else if (isHovered && Pointer is { } position && thumb.Contains(position))
        {
            color = theme.HoveredScrollThumb;
        }

        painter.Box(CreateThumbLine(thumb, width), color, ThumbWidth);
    }

    /// <summary>Gets the visible part in the middle of the thumb.</summary>
    private Rectangle CreateThumbLine(Rectangle thumb, int width)
    {
        if (isHorizontal)
        {
            return thumb.CenterY(width);
        }

        return thumb with { X = thumb.X + (thumb.Width - width) / 2, Width = width };
    }

    /// <summary>Gets a part of <see cref="Place"/> over the whole width of the bar.</summary>
    private Rectangle CreatePart(int start, int length)
        => isHorizontal ? Place with { X = start, Width = length } : Place with { Y = start, Height = length };

    private int GetAlong(Point position) => isHorizontal ? position.X : position.Y;

    private int GetStart(Rectangle part) => isHorizontal ? part.Left : part.Top;

    private int GetEnd(Rectangle part) => isHorizontal ? part.Right : part.Bottom;

    private int GetLength(Rectangle part) => isHorizontal ? part.Width : part.Height;
}
