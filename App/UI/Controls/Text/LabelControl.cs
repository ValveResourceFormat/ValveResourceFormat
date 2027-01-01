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

        protected override ReadOnlySpan<char> HiddenText => IsCut ? Text!.Text : default;

        public bool Wraps { get; set; }

        /// <summary>Largest number of lines of a text that wraps.</summary>
        public int LineLimit { get; set; }

        /// <summary>Position of each line in the width of the longest one.</summary>
        public Alignment Alignment { get; set; }

        /// <summary>Whether the text stands out less.</summary>
        public bool IsSoft { get; set; }

        public override Measurement Measure(int width)
        {
            if (Wraps)
            {
                return Text!.Measure(FontSize, width, LineLimit);
            }

            // A line gives way first, because Painter cuts the text with "..."
            return Text!.Measure(FontSize, int.MaxValue) with { SmallestWidth = 0, UnbrokenWidth = 0 };
        }

        public override void Draw(Painter painter)
        {
            var color = IsSoft || !IsEnabled ? Theme.Current.ContrastSoft : Theme.Current.Contrast;
            painter.Text(Place, Text!, FontSize, color, Wraps, Alignment, LineLimit);
        }
    }

    /// <summary>Shows a text, which is cut with "..." when the space is too small.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="text">Text, which can have line breaks.</param>
    /// <param name="size">Font size.</param>
    /// <param name="wraps">Whether a line that doesn't fit goes on in the next one. Only a word that is longer than a line is broken.</param>
    /// <param name="alignment">Position of each line in the width of the longest one.</param>
    /// <param name="isBold">Whether the text is bold.</param>
    /// <param name="isSoft">Whether the text stands out less.</param>
    public static void Label(this Ui ui, string text, TextSize size = TextSize.Normal, bool wraps = false, Alignment alignment = Alignment.Start, bool isBold = false, bool isSoft = false, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var label = Add(ui, size, wraps, file, line);
        var font = isBold ? TextFont.Bold : TextFont.Regular;

        label.Text = ui.Fonts.Shape(text, font);
        label.Alignment = alignment;
        label.IsSoft = isSoft;
    }

    /// <summary>Shows a formatted text, which can change in each frame without allocating.</summary>
    /// <param name="hasEqualDigits">Whether to use the font for code, in which a number that changes keeps the width.</param>
    /// <param name="lineLimit">Largest number of lines of a text that wraps. The last one is cut with "...".</param>
    /// <inheritdoc cref="Label(Ui, string, TextSize, bool, Alignment, bool, bool, string, int)"/>
    public static void Label(this Ui ui, ref DefaultInterpolatedStringHandler text, TextSize size = TextSize.Normal, bool wraps = false, bool hasEqualDigits = false, int lineLimit = int.MaxValue, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var label = Add(ui, size, wraps, file, line);
        var font = hasEqualDigits ? TextFont.Code : TextFont.Regular;
        label.ChangingText = ui.Fonts.ShapeChanging(text.Text, label.ChangingText, font);
        label.Text = label.ChangingText;
        label.LineLimit = lineLimit;

        // Returns the rented buffer
        text.Clear();
    }

    /// <summary>Shows short texts from left to right. A text that doesn't fit beside the last one goes to the next line as a whole.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="texts">Texts on one line each, without repeated ones.</param>
    public static void Labels(this Ui ui, string[] texts, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var style = new LayoutStyle
        {
            Arrangement = Arrangement.WrappingRow,
            Gap = Theme.LargeSpacing,
            LineGap = Theme.SmallSpacing,
        };

        using (ui.OpenContainer(style, file, line))
        {
            foreach (var text in texts)
            {
                using (ui.Item(text, file, line))
                {
                    ui.Label(text, file: file, line: line);
                }
            }
        }
    }

    /// <summary>Arranges controls from left to right behind their visible name. In a form, all names have the same width.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name of the controls, on one line.</param>
    /// <param name="wraps">Whether controls that don't fit beside the name go below. Not in a form.</param>
    public static Scope Row(this Ui ui, string name, bool wraps = false, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var row = ui.Row(wraps, hasSpacing: true, file: file, line: line);
        ui.RowName = name;

        var label = Add(ui, TextSize.Normal, wraps: false, file, line, new LayoutStyle { IsLabel = true });
        label.Text = ui.Fonts.Shape(name);
        return row;
    }

    /// <summary>Arranges controls from top to bottom below their visible name, such as a dropdown in a sidebar.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name of the controls, on one line.</param>
    /// <param name="namesControls">Whether automation puts the name in front of those of the controls. False for buttons whose texts are enough.</param>
    /// <param name="hasSpacing">Whether there is more space between the content, as for rows of text.</param>
    public static Scope Column(this Ui ui, string name, bool namesControls = true, bool hasSpacing = false, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var gap = hasSpacing ? Theme.Spacing : Theme.SmallSpacing;
        var column = ui.OpenContainer(new LayoutStyle { Arrangement = Arrangement.Column, Gap = gap }, file, line);

        if (namesControls)
        {
            ui.RowName = name;
        }

        ui.Label(name, file: file, line: line);
        return column;
    }

    private static State Add(Ui ui, TextSize size, bool wraps, string file, int line, in LayoutStyle style = default)
    {
        // The label has the text as its name
        var label = ui.Add<State>(Role.Label, string.Empty, file, line, style);
        label.FontSize = ui.Scale.ToFontPixels(size);
        label.Wraps = wraps;
        label.LineLimit = int.MaxValue;
        return label;
    }
}
