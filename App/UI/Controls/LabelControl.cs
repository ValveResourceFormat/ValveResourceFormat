using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Shows a text without background.</summary>
public static class LabelControl
{
    private sealed class State : Control
    {
        public ShapedText? Text { get; set; }

        /// <summary>Text that is not in the cache of <see cref="Fonts"/>, or null until the label shows a formatted text.</summary>
        public ShapedText? ChangingText { get; set; }

        private string LastName = string.Empty;

        /// <summary>Whole text, as the same string until the text changes.</summary>
        public override string Name
        {
            get
            {
                if (!Text!.Text.SequenceEqual(LastName))
                {
                    LastName = Text.Text.ToString();
                }

                return LastName;
            }
        }

        /// <summary>Font size in pixels per em.</summary>
        public int FontSize { get; set; }

        public bool Wraps { get; set; }

        public override Measurement Measure(int width)
        {
            if (Wraps)
            {
                return Text!.Measure(FontSize, width);
            }

            // A line can shrink to nothing, because Painter cuts the text
            return Text!.Measure(FontSize, int.MaxValue) with { SmallestWidth = 0 };
        }

        public override void Draw(Painter painter) => painter.Text(Place, Text!, FontSize, Theme.Current.Contrast, Wraps);
    }

    /// <summary>Shows a text, which is cut with "..." when the space is too small.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="text">Text, which can have line breaks.</param>
    /// <param name="size">Font size.</param>
    /// <param name="wraps">Whether a line that doesn't fit goes on in the next one. Only a word that is too long is cut then.</param>
    public static void Label(this Ui ui, string text, TextSize size = TextSize.Normal, bool wraps = false, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var label = Add(ui, size, wraps, file, line);
        label.Text = ui.Fonts.Shape(text);
    }

    /// <summary>Shows a formatted text, which can change in each frame without allocating.</summary>
    /// <inheritdoc cref="Label(Ui, string, TextSize, bool, string, int)"/>
    public static void Label(this Ui ui, ref DefaultInterpolatedStringHandler text, TextSize size = TextSize.Normal, bool wraps = false, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var label = Add(ui, size, wraps, file, line);
        label.ChangingText = ui.Fonts.ShapeChanging(text.Text, label.ChangingText);
        label.Text = label.ChangingText;

        // Returns the rented buffer
        text.Clear();
    }

    /// <summary>Arranges controls from left to right behind their visible name. In a form, all names have the same width.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name of the controls, on one line.</param>
    public static Scope Row(this Ui ui, string name, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var row = ui.Row(hasSpacing: true, file: file, line: line);
        ui.RowName = name;

        var label = Add(ui, TextSize.Normal, wraps: false, file, line, new LayoutStyle { IsLabel = true });
        label.Text = ui.Fonts.Shape(name);
        return row;
    }

    private static State Add(Ui ui, TextSize size, bool wraps, string file, int line, in LayoutStyle style = default)
    {
        // The label has the text as its name
        var label = ui.Add<State>(Role.Label, string.Empty, file, line, style);
        label.FontSize = ui.Scale.ToFontPixels(Theme.GetFontSize(size));
        label.Wraps = wraps;
        return label;
    }
}
