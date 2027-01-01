using System.Drawing;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Frame around a text field and the small buttons that belong to the text.</summary>
public static class FieldFrameControl
{
    /// <summary>Width of the text in em below which the buttons with <see cref="Ui.NextHideOrder"/> go.</summary>
    internal const int SmallestTextWidth = 5;

    /// <summary>Frame with the look of the text field.</summary>
    internal sealed class State : Control
    {
        public static readonly LayoutStyle Style = new()
        {
            Arrangement = Arrangement.Row,
            Width = Sizing.Grow,
            Padding = new Edges(0, 0, Theme.SmallSpacing, 0),
            Gap = Theme.ThinSpacing,
            AlignY = Alignment.Center,
        };

        /// <summary>Text field of the last build.</summary>
        public TextField? Field { get; set; }

        public override void Draw(Painter painter) => painter.Frame(Place, Theme.Current.AppSoft, Field!.Look);
    }

    /// <summary>Small button with a short text, or with a cross.</summary>
    private sealed class FieldButton : PressableControl
    {
        private static readonly LayoutStyle Style = new() { Padding = new Edges(Theme.SmallSpacing, Theme.ThinSpacing, Theme.SmallSpacing, Theme.ThinSpacing) };

        /// <summary>Text to show, or null for a cross.</summary>
        private ShapedText? Text;

        /// <summary>Font size in pixels per em.</summary>
        private int FontSize;

        private int LineHeight;

        protected override ReadOnlySpan<char> HiddenText => Name;

        public override PointerShape PointerShape => PointerShape.Hand;

        public override bool TakesFocusAt(Point position) => false;

        public static FieldButton Add(Ui ui, string name, string? text, string file, int line)
        {
            var button = ui.Add<FieldButton>(Role.Button, name, file, line, Style);
            button.Text = text == null ? null : ui.Fonts.Shape(text);
            button.FontSize = ui.Scale.ToFontPixels(TextSize.Small);
            button.LineHeight = ui.Fonts.GetLineHeight(button.FontSize);
            return button;
        }

        public override Measurement Measure(int width)
        {
            var shownWidth = Text?.Measure(FontSize, int.MaxValue).Width ?? Scale.ToPixels(Theme.ArrowSize);
            return new Measurement(shownWidth, LineHeight, smallestWidth: shownWidth);
        }

        public override void Draw(Painter painter)
        {
            var isDisabled = Look.State == ControlState.Disabled;

            if (Text == null && isDisabled)
            {
                // Keeps the space, so that the other buttons stay in place
                return;
            }

            painter.FlatButtonFrame(Place, Look, isOn: IsSelected && !isDisabled);

            if (Text == null)
            {
                painter.Cross(ContentPlace.CenterY(ContentPlace.Width), painter.LineWidth, Theme.Current.Contrast);
                return;
            }

            var color = Theme.Current.ContrastSoft;

            if (isDisabled)
            {
                color = Theme.Current.DisabledFrameLine;
            }
            else if (IsSelected)
            {
                color = Theme.Current.Contrast;
            }

            painter.Text(ContentPlace, Text, FontSize, color);
        }
    }

    /// <summary>Draws one frame around a text field and the buttons behind, over the free width.</summary>
    public static Scope FieldFrame(this Ui ui, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        => ui.Enter(ui.Add<State>(Role.Group, string.Empty, file, line, State.Style), file, line);

    /// <summary>Shows a small button for an option of the text, inside of a <see cref="FieldFrame"/>. A click leaves the focus in the text.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for the tooltip and automation.</param>
    /// <param name="text">Short text to show.</param>
    /// <param name="isOn">Whether the option is on, replaced after each change by the user.</param>
    /// <returns>Whether the user changed the option.</returns>
    public static bool FieldToggle(this Ui ui, string name, string text, ref bool isOn, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        => FieldButton.Add(ui, name, text, file, line).Toggle(ref isOn);

    /// <summary>Shows a small cross at the end of a <see cref="FieldFrame"/>. A disabled one leaves only its space.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for the tooltip and automation.</param>
    /// <returns>Whether the user pressed the cross.</returns>
    public static bool FieldCross(this Ui ui, string name, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        => FieldButton.Add(ui, name, text: null, file, line).IsClicked;
}
