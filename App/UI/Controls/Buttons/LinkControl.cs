using System.Drawing;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Underlined text that opens a page.</summary>
public static class LinkControl
{
    private sealed class State : PressableControl
    {
        public ShapedText? Text { get; set; }

        /// <summary>Font size in pixels per em.</summary>
        public int FontSize { get; set; }

        public override PointerShape PointerShape => PointerShape.Hand;

        public override Measurement Measure(int width) => Text!.Measure(FontSize, width);

        public override void Draw(Painter painter)
        {
            var theme = Theme.Current;
            var color = Look.State switch
            {
                ControlState.Pressed => theme.Accent,
                ControlState.Disabled => theme.ContrastSoft,
                _ => theme.Contrast,
            };

            painter.Text(Place, Text!, FontSize, color, wraps: true);
            DrawUnderlines(painter, color);

            if (Look.HasFocusRing)
            {
                var frame = Rectangle.Inflate(Place, painter.Scale.ToPixels(Theme.ThinSpacing), 0);
                painter.Border(frame, theme.FocusedFrameLine);
            }
        }

        private void DrawUnderlines(Painter painter, Color color)
        {
            var top = Place.Y + Text!.Font.GetBaseline(FontSize) + painter.LineWidth;
            var line = default(TextLine);

            while (line.EndPiece < Text.PieceCount)
            {
                line = Text.GetNextLine(line, FontSize, Place.Width);
                painter.Box(new Rectangle(Place.X, top, line.Width, painter.LineWidth), color);
                top += Text.Font.GetLineHeight(FontSize);
            }
        }
    }

    /// <summary>Shows a link. A text that doesn't fit goes on in the next line.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="text">Text, which is also the name for automation.</param>
    /// <returns>Whether the user pressed the link.</returns>
    public static bool Link(this Ui ui, string text, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var link = ui.Add<State>(Role.Link, text, file, line);

        link.Text = ui.Fonts.Shape(text);
        link.FontSize = ui.Scale.ToFontPixels(TextSize.Normal);
        return link.IsClicked;
    }
}
