using System.Drawing;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Box of a check box or of a row in a list, or circle of a radio button.</summary>
internal static class ItemBox
{
    /// <summary>Width and height in pixels at 100% scale.</summary>
    public const int Size = 15;

    /// <summary>Space in pixels at 100% scale between the edge and the mark.</summary>
    private const int Padding = Theme.SmallSpacing;

    private const int BoxRadius = 3;

    /// <summary>Width of the lines of the mark in pixels at 100% scale.</summary>
    private const int MarkWidth = 2;

    /// <summary>Style of a control that is only the box.</summary>
    public static readonly LayoutStyle Style = new() { Width = Sizing.Fixed(Size), Height = Sizing.Fixed(Size) };

    /// <param name="painter">Painter of the control around.</param>
    /// <param name="place">Place of the box in pixels of the window.</param>
    /// <param name="look">Look of the check box, row or radio button.</param>
    /// <param name="isChecked">Whether the box has a mark.</param>
    /// <param name="isRound">Whether to draw the circle of a radio button.</param>
    public static void Draw(Painter painter, Rectangle place, ControlLook look, bool isChecked, bool isRound = false)
    {
        var radius = isRound ? Size : BoxRadius;

        if (isChecked)
        {
            DrawChecked(painter, place, look, radius, isRound);
        }
        else
        {
            DrawEmpty(painter, place, look, radius);
        }

        if (look.HasFocusRing)
        {
            painter.FocusFrame(place, radius);
        }
    }

    private static void DrawEmpty(Painter painter, Rectangle place, ControlLook look, int radius)
    {
        var theme = Theme.Current;

        var line = look.State switch
        {
            ControlState.Normal => theme.CheckBoxLine,
            ControlState.Disabled => theme.DisabledCheckBoxLine,
            _ => theme.HoveredCheckBoxLine,
        };

        var fill = look.IsHoveredOrPressed ? theme.HoveredCheckBox : theme.CheckBox;

        painter.Box(place, fill, radius);
        painter.Border(place, line, radius: radius);
    }

    private static void DrawChecked(Painter painter, Rectangle place, ControlLook look, int radius, bool isRound)
    {
        var theme = Theme.Current;

        var fill = look.State switch
        {
            ControlState.Normal => theme.Accent,
            ControlState.Disabled => theme.DisabledChecked,
            _ => theme.HoveredChecked,
        };

        var mark = look.State == ControlState.Disabled ? theme.DisabledCheckMark : Theme.CheckMark;
        var padding = painter.Scale.ToPixels(Padding);
        var markPlace = Rectangle.Inflate(place, -padding, -padding);

        painter.Box(place, fill, radius);

        if (isRound)
        {
            painter.Box(markPlace, mark, radius);
        }
        else
        {
            painter.CheckMark(markPlace, painter.Scale.ToPixels(MarkWidth), mark);
        }
    }
}
