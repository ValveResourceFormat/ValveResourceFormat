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

    private abstract class BarButton : PressableControl
    {
        public Scale Scale { get; set; }

        public override bool TakesFocusOnPress => false;

        public override PointerShape PointerShape => PointerShape.Arrow;
    }

    private sealed class IconButton : BarButton
    {
        protected override string HiddenText => Name;

        public override void Draw(Painter painter)
        {
            var theme = Theme.Current;

            painter.TitleBarFill(Place, Look.State, theme.ControlBoxHighlight, theme.Contrast);

            if (Look.HasFocusRing)
            {
                painter.Border(Place, theme.Contrast);
            }
        }
    }

    /// <summary>Button of the system. The platform handles the clicks and shows the tooltip, and the control only draws.</summary>
    private abstract class SystemButton : BarButton
    {
        /// <summary>Width of the lines in pixels.</summary>
        protected int LineWidth => Scale.ToFramePixels(1);

        public override bool TakesFocus => false;

        public override bool OnAction(Ui ui, ControlAction action, string? value) => false;

        /// <summary>Gets the place of the mark in the middle of the button.</summary>
        protected Rectangle GetMarkPlace()
        {
            var size = Scale.ToFramePixels(MarkSize);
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

            var mark = GetMarkPlace();
            painter.Box(new Rectangle(mark.X, Place.Y + Place.Height / 2 - (LineWidth + 1) / 2, mark.Width, LineWidth), theme.Contrast);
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
            var mark = GetMarkPlace();
            var outside = (LineWidth + 1) / 2;
            var square = new Rectangle(mark.X - outside, mark.Y - outside, mark.Width + LineWidth, mark.Height + LineWidth);

            if (!IsMaximized)
            {
                DrawSquare(painter, square, theme.Contrast);
                return;
            }

            // Only the upper and right line of the square behind show
            var offset = Scale.ToFramePixels(RestoreOffset);
            DrawSquare(painter, Rectangle.FromLTRB(square.Left, square.Top + offset, square.Right - offset, square.Bottom), theme.Contrast);
            painter.Box(Rectangle.FromLTRB(mark.Left + offset, square.Top, square.Right, square.Top + LineWidth), theme.Contrast);
            painter.Box(Rectangle.FromLTRB(square.Right - LineWidth, square.Top, square.Right, mark.Bottom - offset), theme.Contrast);
        }

        private void DrawSquare(Painter painter, Rectangle square, Color color)
        {
            painter.Box(square with { Height = LineWidth }, color);
            painter.Box(square with { Y = square.Bottom - LineWidth, Height = LineWidth }, color);
            painter.Box(square with { Width = LineWidth }, color);
            painter.Box(square with { X = square.Right - LineWidth, Width = LineWidth }, color);
        }
    }

    private sealed class CloseButton : SystemButton
    {
        public override TitleBarPart TitleBarPart => TitleBarPart.Close;

        public override void Draw(Painter painter)
        {
            var theme = Theme.Current;

            painter.TitleBarFill(Place, Look.State, theme.ControlBoxHighlightCloseButton, Color.White);

            // Black would be hard to see on red
            var color = Look.State == ControlState.Normal ? theme.Contrast : Color.White;
            painter.Cross(GetMarkPlace(), LineWidth, color);
        }
    }

    /// <summary>Shows a button of the app beside those of the system.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="icon">Icon in the middle of the button.</param>
    /// <param name="name">Name for automation.</param>
    /// <returns>Whether the user pressed the button.</returns>
    public static bool TitleBarButton(this Ui ui, Icon icon, string name, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var button = Add<IconButton>(ui, name, file, line);

        using (ui.Enter(button, file, line))
        {
            ItemIcon.Add(ui, icon, IconSize);
        }

        return button.IsClicked;
    }

    /// <summary>Shows the minimize, maximize and close button. The system handles their clicks.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="isMaximized">Whether the window is maximized, so that the second button restores the window.</param>
    public static void WindowButtons(this Ui ui, bool isMaximized, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        Add<MinimizeButton>(ui, "Minimize", file, line);
        Add<MaximizeButton>(ui, isMaximized ? "Restore" : "Maximize", file, line).IsMaximized = isMaximized;
        Add<CloseButton>(ui, "Close", file, line);
    }

    private static T Add<T>(Ui ui, string name, string file, int line) where T : BarButton, new()
    {
        var button = ui.Add<T>(Role.Button, name, file, line, new LayoutStyle
        {
            Width = Sizing.Fixed(ButtonWidth),
            Height = Sizing.Grow,
            AlignX = Alignment.Center,
            AlignY = Alignment.Center,
        });

        button.Scale = ui.Scale;
        return button;
    }
}
