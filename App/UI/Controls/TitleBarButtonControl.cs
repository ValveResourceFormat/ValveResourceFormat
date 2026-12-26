using System.Drawing;
using System.Runtime.CompilerServices;
using Source2Viewer.UI.Core;
using Source2Viewer.UI.Drawing;

namespace Source2Viewer.UI.Controls;

/// <summary>Buttons at the right end of the title bar.</summary>
public static class TitleBarButtonControl
{
    // Sizes in pixels at 100% scale
    private const int ButtonWidth = 45;
    private const int ButtonHeight = 35;
    private const int IconSize = 16;
    private const int MarkSize = 10;

    /// <summary>Distance between the two squares of the restore button.</summary>
    private const int RestoreOffset = 2;

    private abstract class BarButton : PressableControl
    {
        public Scale Scale { get; set; }

        public override bool TakesFocusOnPress => false;

        public override PointerShape PointerShape => PointerShape.Arrow;

        public override Measurement Measure(int width)
        {
            var buttonWidth = Scale.ToFramePixels(ButtonWidth);
            return new Measurement(buttonWidth, Scale.ToFramePixels(ButtonHeight), SmallestWidth: buttonWidth);
        }

        /// <summary>Fills the button while hovered or pressed.</summary>
        /// <param name="painter">Painter of the window.</param>
        /// <param name="hovered">Color under the pointer.</param>
        /// <param name="mark">Color of the icon or mark. A pressed button mixes a quarter of this color into the fill.</param>
        protected void Fill(Painter painter, Color hovered, Color mark)
        {
            if (Look.State == ControlState.Hovered)
            {
                painter.Box(Place, hovered);
            }
            else if (Look.State == ControlState.Pressed)
            {
                painter.Box(Place, Theme.Mix(hovered, mark, 0.25f));
            }
        }

        /// <summary>Gets a square in the middle of the button. The size is at 100% scale.</summary>
        protected Rectangle GetMiddle(int size)
        {
            var pixels = Scale.ToFramePixels(size);
            return new Rectangle(Place.X + (Place.Width - pixels) / 2, Place.Y + (Place.Height - pixels) / 2, pixels, pixels);
        }
    }

    private sealed class IconButton : BarButton
    {
        public Icon? Icon { get; set; }

        public override void Draw(Painter painter)
        {
            var theme = Theme.Current;

            painter.TitleBar = painter.TitleBar with { AppButton = Place };
            Fill(painter, theme.ControlBoxHighlight, theme.Contrast);
            painter.Icon(GetMiddle(IconSize), Icon!, theme.Contrast);

            if (Look.HasFocusRing)
            {
                painter.Border(Place, theme.Contrast);
            }
        }
    }

    /// <summary>Button of the system. The platform handles the clicks, and the control only draws.</summary>
    private abstract class SystemButton : BarButton
    {
        /// <summary>Width of the lines in pixels.</summary>
        protected int LineWidth => Scale.ToFramePixels(1);

        public override bool TakesFocus => false;

        public override bool OnAction(Ui ui, ControlAction action, string? value) => false;
    }

    private sealed class MinimizeButton : SystemButton
    {
        public override void Draw(Painter painter)
        {
            var theme = Theme.Current;

            painter.TitleBar = painter.TitleBar with { Minimize = Place };
            Fill(painter, theme.ControlBoxHighlight, theme.Contrast);

            var mark = GetMiddle(MarkSize);
            painter.Box(new Rectangle(mark.X, Place.Y + Place.Height / 2 - (LineWidth + 1) / 2, mark.Width, LineWidth), theme.Contrast);
        }
    }

    private sealed class MaximizeButton : SystemButton
    {
        public bool IsMaximized { get; set; }

        public override void Draw(Painter painter)
        {
            var theme = Theme.Current;

            painter.TitleBar = painter.TitleBar with { Maximize = Place };
            Fill(painter, theme.ControlBoxHighlight, theme.Contrast);

            // The lines are centered on the edges of the mark
            var mark = GetMiddle(MarkSize);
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
        public override void Draw(Painter painter)
        {
            var theme = Theme.Current;

            painter.TitleBar = painter.TitleBar with { Close = Place };
            Fill(painter, theme.ControlBoxHighlightCloseButton, Color.White);

            // Black would be hard to see on red
            var color = Look.State == ControlState.Normal ? theme.Contrast : Color.White;
            painter.Cross(GetMiddle(MarkSize), LineWidth, color);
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
        button.Icon = icon;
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
        var button = ui.Add<T>(Role.Button, name, file, line);
        button.Scale = ui.Scale;
        return button;
    }
}
