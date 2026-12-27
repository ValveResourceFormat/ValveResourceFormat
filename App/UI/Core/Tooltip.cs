using System.Drawing;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Core;

/// <summary>Tooltip of a <see cref="UiWindow"/>, for the control under the pointer or the one with the focus. Only one shows at a time.</summary>
internal sealed class Tooltip : Control
{
    public static readonly LayoutStyle Style = new() { Padding = Theme.FramePadding };

    /// <summary>Control under the pointer with a tooltip, or null.</summary>
    private Control? Pointed;

    /// <summary>Control whose tooltip shows, or will show at <see cref="ShowTime"/>. Null for none, also after an input has hidden the tooltip.</summary>
    public Control? Owner { get; private set; }

    /// <summary>Whether a key has started the tooltip, and not the pointer. <see cref="Update"/> then sets <see cref="Owner"/>.</summary>
    private bool IsForFocus;

    private TimeSpan ShowTime;

    /// <summary>End of the time in which the next tooltip shows without a delay, after the pointer has left a control.</summary>
    private TimeSpan NeighbourTime;

    /// <summary>Place in pixels of the window that the tooltip shows beside.</summary>
    private Rectangle Anchor;

    private ShapedText? Text;

    /// <summary>Font size in pixels per em.</summary>
    private int FontSize;

    /// <summary><see cref="Theme.LargestHintWidth"/> in pixels, or the width of the longest word.</summary>
    private int WrapWidth;

    public bool IsShown { get; private set; }

    /// <summary>Hides the tooltip until the pointer goes to another control, or a key moves the focus.</summary>
    public void Hide()
    {
        Owner = null;
        IsForFocus = false;
        IsShown = false;
        NeighbourTime = TimeSpan.MinValue;
    }

    /// <summary>Starts the delay for the control that has the focus in the next painted build. Call when a key moves the focus, or chooses another item.</summary>
    public void FollowFocus(Ui ui)
    {
        Hide();
        IsForFocus = true;
        ShowTime = ui.Time + ui.InputSettings.HoverTime;
    }

    /// <summary>Starts the delay when the pointer has reached another control. The tooltip switches at once while one shows.</summary>
    /// <param name="ui">Builder of the window.</param>
    /// <param name="pointed">Control under the pointer with a tooltip, or null.</param>
    public void FollowPointer(Ui ui, Control? pointed)
    {
        if (pointed == Pointed)
        {
            return;
        }

        Pointed = pointed;
        var showsAtOnce = IsShown || ui.Time < NeighbourTime;

        if (pointed != null)
        {
            Owner = pointed;
            IsForFocus = false;
            IsShown = false;
            ShowTime = showsAtOnce ? ui.Time : ui.Time + ui.InputSettings.HoverTime;
        }
        else if (!IsForFocus)
        {
            Hide();

            // There can be a small gap to the neighbour
            NeighbourTime = showsAtOnce ? ui.Time + ui.InputSettings.HoverTime : TimeSpan.MinValue;
        }
    }

    /// <summary>Shows the tooltip after the delay, or requests a frame for that time. Call after the content is painted, which finds the texts that are cut.</summary>
    /// <returns>Place to show the tooltip beside, or null to show none.</returns>
    public Rectangle? Update(Ui ui)
    {
        if (IsForFocus)
        {
            var focused = FindFocused(ui);
            Owner ??= focused;

            if (focused == null || focused != Owner)
            {
                Hide();
            }
        }

        if (Owner is not { TooltipText.Length: > 0 } owner)
        {
            IsShown = false;
            return null;
        }

        if (ui.Time < ShowTime)
        {
            ui.WakeAt(ShowTime);
            return null;
        }

        if (IsForFocus)
        {
            var visiblePlace = Rectangle.Intersect(owner.Place, owner.Clip);

            if (visiblePlace.IsEmpty)
            {
                // Scrolled or clipped out of view
                IsShown = false;
                return null;
            }

            Anchor = Rectangle.Inflate(visiblePlace, 0, ui.Scale.ToPixels(Theme.SmallSpacing));
        }
        else if (!IsShown || IsUnderPointer(ui))
        {
            Anchor = GetPointerPlace(ui);
        }

        IsShown = true;
        FontSize = ui.Scale.ToFontPixels(Theme.GetFontSize(TextSize.Small));
        Text = ui.Fonts.ShapeChanging(owner.TooltipText, Text);
        WrapWidth = Math.Max(ui.Scale.ToPixels(Theme.LargestHintWidth), Text.Measure(FontSize, int.MaxValue).SmallestWidth);
        return Anchor;
    }

    /// <summary>Finds the chosen item of a menu, or else the part with the focus. Null while another window is active.</summary>
    private static Control? FindFocused(Ui ui)
    {
        if (!ui.IsWindowActive)
        {
            return null;
        }

        return ui.Layers.IsActive ? ui.Layers.Chosen : ui.Focus.Control?.FocusedPart;
    }

    /// <summary>Gets the place that the arrow of the pointer covers, with a little space above.</summary>
    private static Rectangle GetPointerPlace(Ui ui)
    {
        var pointer = ui.Pointer!.Value;
        var space = ui.Scale.ToPixels(Theme.SmallSpacing);

        return Rectangle.FromLTRB(pointer.X, pointer.Y - space, pointer.X, pointer.Y + ui.Scale.ToPixels(Theme.PointerSize));
    }

    /// <summary>Whether the pointer has moved onto the tooltip.</summary>
    private bool IsUnderPointer(Ui ui)
    {
        var pointer = GetPointerPlace(ui);
        return pointer.X >= Place.Left && pointer.X < Place.Right && pointer.Bottom > Place.Top && pointer.Top < Place.Bottom;
    }

    public override Measurement Measure(int width) => Text!.Measure(FontSize, Math.Min(width, WrapWidth));

    public override void Draw(Painter painter)
    {
        var theme = Theme.Current;

        painter.Shadow(Place, Theme.FrameRadius);
        painter.Box(Place, theme.Tooltip, Theme.FrameRadius);
        painter.Border(Place, theme.TooltipLine, radius: Theme.FrameRadius);
        painter.Text(ContentPlace, Text!, FontSize, theme.TooltipText, wraps: true);
    }
}
