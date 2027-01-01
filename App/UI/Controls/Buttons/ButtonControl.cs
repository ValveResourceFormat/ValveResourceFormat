using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Button with a text.</summary>
public static class ButtonControl
{
    private sealed class State : PressableControl
    {
        /// <summary>Space on each side that a text takes from the padding before it is cut, in pixels at 100% scale.</summary>
        private const int SparePadding = Theme.SmallSpacing;

        public ShapedText? Text { get; set; }

        /// <summary>Text that sets the width, or null for <see cref="Text"/>.</summary>
        public ShapedText? WidestText { get; set; }

        public ShapedText? Dots { get; set; }

        public bool IsDefault { get; set; }

        public bool IsAccented { get; set; }

        public bool Wraps { get; set; }

        public bool IsMovedByPress { get; set; }

        public override bool MovesUnderPointer => IsMovedByPress;

        public override PointerShape PointerShape => PointerShape.Hand;

        /// <summary>Index of the character with a line below, or null.</summary>
        public int? UnderlinedIndex { get; set; }

        /// <summary>Font size in pixels per em.</summary>
        public int FontSize { get; set; }

        /// <summary>Measures the text. One that doesn't wrap stays whole until the words beside the button break, and always in a toolbar.</summary>
        public override Measurement Measure(int width)
        {
            if (Wraps)
            {
                return Text!.Measure(FontSize, width);
            }

            var text = (WidestText ?? Text!).MeasureCut(FontSize, Dots!);

            // A toolbar never cuts the text of a button
            var smallestWidth = IsInToolbar ? text.Width : Math.Max(text.SmallestWidth - 2 * Scale.ToPixels(SparePadding), 0);
            return text with { SmallestWidth = smallestWidth, UnbrokenWidth = text.Width };
        }

        public override void Draw(Painter painter)
        {
            var theme = Theme.Current;
            var textColor = Look.State == ControlState.Disabled ? theme.DisabledButtonText : theme.Contrast;

            painter.ButtonFrame(Place, Look, IsDefault, isOn: IsSelected, isAccented: IsAccented);

            if (Wraps)
            {
                painter.Text(ContentPlace, Text!, FontSize, textColor, wraps: true, isCentered: true);
            }
            else
            {
                var place = ContentPlace;

                if (Text!.Measure(FontSize, int.MaxValue).Width > place.Width)
                {
                    place.Inflate(Scale.ToPixels(SparePadding), 0);
                }

                painter.CenteredText(place, Text, FontSize, textColor, UnderlinedIndex);
            }
        }
    }

    /// <summary>Shows a button, as wide as the text or the sidebar around. The text is cut with "..." when the space is too small.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="text">Text, which is also the name for automation.</param>
    /// <param name="size">Font size.</param>
    /// <param name="isDefault">Whether Enter presses the button from anywhere in the dialog around. Never for an action that destroys something.</param>
    /// <param name="accessKey">Letter in upper case that presses the button together with Alt, or null. Underlined in the text, unless that wraps.</param>
    /// <param name="wraps">Whether the text goes on in another line and is not cut.</param>
    /// <param name="movesUnderPointer">Whether a press can bring another button under the pointer, which then ignores the second press of a double click.</param>
    /// <param name="widestText">Longest text of a button whose text changes but doesn't wrap, which keeps the width the same. Null for <paramref name="text"/>.</param>
    /// <param name="isAccented">Whether the button has the accent color, for the one action that a page of texts offers.</param>
    /// <returns>Whether the user pressed the button.</returns>
    public static bool Button(this Ui ui, string text, TextSize size = TextSize.Normal, bool isDefault = false, char? accessKey = null, bool wraps = false, bool movesUnderPointer = false, string? widestText = null, bool isAccented = false, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var button = Add(ui, text, size, file, line);

        button.WidestText = widestText == null ? null : ui.Fonts.Shape(widestText);
        button.IsDefault = isDefault;
        button.IsAccented = isAccented;
        button.Wraps = wraps;
        button.IsMovedByPress = movesUnderPointer;

        if (isDefault)
        {
            button.Dialog!.DefaultButton = button;
        }

        button.AccessKey = accessKey;
        button.UnderlinedIndex = accessKey is { } letter ? MenuControl.FindLetter(text, letter) : null;
        return button.IsClicked;
    }

    /// <summary>Shows a button that switches between on and off.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="text">Text, which is also the name for automation.</param>
    /// <param name="isOn">Whether the button is on, replaced after each change by the user.</param>
    /// <returns>Whether the user changed the button.</returns>
    public static bool ToggleButton(this Ui ui, string text, ref bool isOn, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        => Add(ui, text, TextSize.Normal, file, line).Toggle(ref isOn);

    /// <inheritdoc cref="ToggleButton(Ui, string, ref bool, string, int)"/>
    public static void ToggleButton(this Ui ui, string text, IValue<bool> isOn, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var value = isOn.Value;

        if (ui.ToggleButton(text, ref value, file, line))
        {
            isOn.Set(value);
        }
    }

    private static State Add(Ui ui, string text, TextSize size, string file, int line)
    {
        var button = ui.Add<State>(Role.Button, text, file, line, new LayoutStyle { Width = ui.WidthOfButton, Padding = Theme.FramePadding });

        button.Text = ui.Fonts.Shape(text);
        button.Dots = ui.Fonts.ShapeDots(button.Text.Font);
        button.FontSize = ui.Scale.ToFontPixels(size);
        return button;
    }
}
