using System.Drawing;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Buttons at the right end of the title bar.</summary>
public static class TitleBarButtonControl
{
    // Sizes in pixels at 100% scale
    private const int ButtonWidth = 45;
    private const int IconSize = 16;
    private const int MarkSize = 10;

    /// <summary>Distance between the two squares of the restore button.</summary>
    private const int RestoreOffset = 2;

    private static readonly LayoutStyle ButtonStyle = new()
    {
        Width = Sizing.Fixed(ButtonWidth),
        Height = Sizing.Grow,
        AlignX = Alignment.Center,
        AlignY = Alignment.Center,
    };

    private sealed class IconButton : PressableControl
    {
        public override bool TakesFocusAt(Point position) => false;

        protected override ReadOnlySpan<char> HiddenText => Name;

        public override void Draw(Painter painter)
        {
            var theme = Theme.Current;

            painter.TitleBarFill(Place, Look.State, theme.ControlBoxHighlight, theme.Contrast, Theme.FrameRadius);

            if (Look.HasFocusRing)
            {
                painter.Border(Place, theme.FocusedFrameLine, radius: Theme.FrameRadius);
            }
        }
    }

    /// <summary>Button of the system. The platform handles the clicks and shows the tooltip, and the control only draws.</summary>
    private abstract class SystemButton : Control
    {
        public override bool IsInteractive => true;

        public override bool TakesFocus => false;

        /// <summary>Gets the width of the lines in pixels.</summary>
        protected static int GetLineWidth(Painter painter) => painter.Scale.ToFramePixels(1);

        /// <summary>Gets the place of the mark in the middle of the button.</summary>
        protected Rectangle GetMarkPlace(Painter painter)
        {
            var size = painter.Scale.ToFramePixels(MarkSize);
            return new Rectangle(Place.X + (Place.Width - size) / 2, Place.Y + (Place.Height - size) / 2, size, size);
        }
    }

    private sealed class MinimizeButton : SystemButton
    {
        public override TitleBarPart TitleBarPart => TitleBarPart.Minimize;

        public override void Draw(Painter painter)
        {
            var theme = Theme.Current;

            painter.TitleBarFill(Place, Look.State, theme.ControlBoxHighlight, theme.Contrast);

            var mark = GetMarkPlace(painter);
            var lineWidth = GetLineWidth(painter);
            painter.Box(new Rectangle(mark.X, Place.Y + Place.Height / 2 - (lineWidth + 1) / 2, mark.Width, lineWidth), theme.Contrast);
        }
    }

    private sealed class MaximizeButton : SystemButton
    {
        public bool IsMaximized { get; set; }

        public override TitleBarPart TitleBarPart => TitleBarPart.Maximize;

        public override void Draw(Painter painter)
        {
            var theme = Theme.Current;

            painter.TitleBarFill(Place, Look.State, theme.ControlBoxHighlight, theme.Contrast);

            // The lines are centered on the edges of the mark
            var mark = GetMarkPlace(painter);
            var lineWidth = GetLineWidth(painter);
            var outside = (lineWidth + 1) / 2;
            var square = new Rectangle(mark.X - outside, mark.Y - outside, mark.Width + lineWidth, mark.Height + lineWidth);

            if (!IsMaximized)
            {
                DrawSquare(painter, square, theme.Contrast);
                return;
            }

            // Only the upper and right line of the square behind show
            var offset = painter.Scale.ToFramePixels(RestoreOffset);
            DrawSquare(painter, Rectangle.FromLTRB(square.Left, square.Top + offset, square.Right - offset, square.Bottom), theme.Contrast);
            painter.Box(Rectangle.FromLTRB(mark.Left + offset, square.Top, square.Right, square.Top + lineWidth), theme.Contrast);
            painter.Box(Rectangle.FromLTRB(square.Right - lineWidth, square.Top, square.Right, mark.Bottom - offset), theme.Contrast);
        }

        private static void DrawSquare(Painter painter, Rectangle square, Color color)
        {
            var lineWidth = GetLineWidth(painter);

            painter.Box(square with { Height = lineWidth }, color);
            painter.Box(square with { Y = square.Bottom - lineWidth, Height = lineWidth }, color);
            painter.Box(square with { Width = lineWidth }, color);
            painter.Box(square with { X = square.Right - lineWidth, Width = lineWidth }, color);
        }
    }

    private sealed class CloseButton : SystemButton
    {
        public override TitleBarPart TitleBarPart => TitleBarPart.Close;

        public override void Draw(Painter painter)
        {
            painter.TitleBarFill(Place, Look.State, Theme.ControlBoxHighlightCloseButton, Theme.ControlBoxCloseButtonMark);

            var color = Look.State == ControlState.Normal ? Theme.Current.Contrast : Theme.ControlBoxCloseButtonMark;
            painter.Cross(GetMarkPlace(painter), GetLineWidth(painter), color);
        }
    }

    /// <summary>Shows a button of the app beside those of the system.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="icon">Icon in the middle of the button.</param>
    /// <param name="name">Name for automation.</param>
    /// <returns>Whether the user pressed the button.</returns>
    public static bool TitleBarButton(this Ui ui, Icon icon, string name, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        // Keep the fill apart from the top edge and the window buttons
        var padding = new Edges(0, Theme.SmallSpacing, Theme.SmallSpacing, Theme.SmallSpacing);

        using (ui.OpenContainer(new LayoutStyle { Padding = padding }, file, line))
        {
            var button = ui.Add<IconButton>(Role.Button, name, file, line, ButtonStyle);

            using (ui.Enter(button, file, line))
            {
                ItemIcon.Add(ui, icon, IconSize);
            }

            return button.IsClicked;
        }
    }

    /// <summary>Shows the minimize, maximize and close button. The system handles their clicks.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="isMaximized">Whether the window is maximized, so that the second button restores the window.</param>
    public static void WindowButtons(this Ui ui, bool isMaximized, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var maximizeName = isMaximized ? "Restore" : "Maximize";

        ui.Add<MinimizeButton>(Role.Button, "Minimize", file, line, ButtonStyle);
        ui.Add<MaximizeButton>(Role.Button, maximizeName, file, line, ButtonStyle).IsMaximized = isMaximized;
        ui.Add<CloseButton>(Role.Button, "Close", file, line, ButtonStyle);
    }
}
