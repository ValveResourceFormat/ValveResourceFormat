using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Controls;

/// <summary>A few short choices beside each other in a frame, of which one is on.</summary>
public static class SwitcherControl
{
    private sealed class Group : RadioGroup
    {
        public static readonly LayoutStyle Style = new()
        {
            Arrangement = Arrangement.Row,
            Width = Sizing.Grow,
            GrowsEvenly = true,

            // With the line of the frame
            Padding = new Edges(Theme.ThinSpacing + 1),
            Gap = Theme.ThinSpacing,
        };

        /// <summary>Draws the frame. Only the choice under the pointer shows the pointer.</summary>
        public override void Draw(Painter painter)
        {
            var look = Look.IsHoveredOrPressed ? Look with { State = ControlState.Normal } : Look;
            painter.Frame(Place, Theme.Current.AppSoft, look);
        }
    }

    private sealed class Choice : RadioButton
    {
        public static readonly LayoutStyle Style = new()
        {
            Width = Sizing.Grow,
            Padding = new Edges(10, Theme.ThinSpacing, 10, Theme.ThinSpacing),
        };

        /// <summary>Padding on each side that the text can take in a narrow switcher, in pixels at 100% scale.</summary>
        private const int SparePadding = Theme.SmallSpacing;

        /// <summary>Radius of the fill in pixels at 100% scale.</summary>
        private const int FillRadius = 3;

        private ShapedText? Text;

        /// <summary>Font size in pixels per em.</summary>
        private int FontSize;

        public override void Build(Ui ui, string file, int line)
        {
            Text = ui.Fonts.Shape(Name);
            FontSize = Scale.ToFontPixels(TextSize.Normal);
        }

        /// <summary>Measures the text, which is never cut.</summary>
        public override Measurement Measure(int width)
        {
            var text = Text!.Measure(FontSize, int.MaxValue);
            return new Measurement(text.Width, text.Height, Math.Max(text.Width - 2 * Scale.ToPixels(SparePadding), 0));
        }

        public override void Draw(Painter painter)
        {
            var theme = Theme.Current;

            if (IsSelected)
            {
                painter.Box(Place, theme.UnfocusedRow, FillRadius);
            }
            else if (Look.IsHoveredOrPressed)
            {
                painter.Box(Place, theme.HoveredRow, FillRadius);
            }

            var color = IsEnabled ? theme.Contrast : theme.DisabledButtonText;
            painter.CenteredText(Place, Text!, FontSize, color);
        }
    }

    /// <summary>
    /// Shows a few short choices beside each other, over the free width. No text is cut.
    /// The switcher is one stop of the Tab key, and the arrow keys choose at once.
    /// </summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for automation.</param>
    /// <param name="selected">Index of the choice that is on, replaced after each other choice of the user.</param>
    /// <param name="texts">Text of each choice, at least one and all different.</param>
    /// <returns>Whether the user chose another one.</returns>
    public static bool Switcher(this Ui ui, string name, ref int selected, IReadOnlyList<string> texts, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var group = ui.Add<Group>(Role.RadioGroup, name, file, line, Group.Style);
        return group.AddButtons<Choice>(ui, ref selected, texts, Choice.Style, file, line);
    }
}
