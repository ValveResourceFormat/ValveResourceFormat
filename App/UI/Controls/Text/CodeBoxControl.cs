using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Shows a short text in the font for code, in a frame. <see cref="TextViewerControl"/> is for whole files.</summary>
public static class CodeBoxControl
{
    private sealed class State : Control
    {
        public ShapedText? Text { get; set; }

        /// <summary>Font size in pixels per em.</summary>
        public int FontSize { get; set; }

        public override Measurement Measure(int width) => Text!.Measure(FontSize, width);

        public override void Draw(Painter painter)
        {
            var theme = Theme.Current;

            painter.Box(Place, theme.AppSoft, Theme.FrameRadius);
            painter.Border(Place, theme.Border, radius: Theme.FrameRadius);
            painter.Text(ContentPlace, Text!, FontSize, theme.Contrast, wraps: true);
        }
    }

    /// <summary>Shows a text over the free width and with the height of all lines, which wrap.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="text">Text, which can have line breaks.</param>
    public static void CodeBox(this Ui ui, string text, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var box = ui.Add<State>(Role.Label, text, file, line, new LayoutStyle { Width = Sizing.Grow, Padding = new Edges(Theme.LargeSpacing) });
        box.Text = ui.Fonts.Shape(text, TextFont.Code);
        box.FontSize = ui.Scale.ToFontPixels(TextSize.Small);
    }
}
