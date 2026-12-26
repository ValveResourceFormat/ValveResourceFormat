using System.Runtime.CompilerServices;
using Source2Viewer.UI.Core;
using Source2Viewer.UI.Drawing;
using Source2Viewer.UI.Text;

namespace Source2Viewer.UI.Controls;

/// <summary>Button with a text.</summary>
public static class ButtonControl
{
    private sealed class State : Control
    {
        public ShapedText? Text { get; set; }

        /// <summary>Font size in pixels per em.</summary>
        public int FontSize { get; set; }

        // The button can shrink to the frame, because Painter cuts the text
        public override Measurement Measure(int width) => Text!.Measure(FontSize, int.MaxValue) with { SmallestWidth = 0 };

        public override bool OnInput(Ui ui, in InputEvent input)
        {
            var hasOtherModifiers = (input.Modifiers & ~KeyModifiers.Shift) != 0;

            if (input is not { Kind: InputKind.KeyPressed, Key: Key.Enter } || hasOtherModifiers)
            {
                return false;
            }

            IsClicked = !input.IsRepeat;
            return true;
        }

        public override bool OnAction(Ui ui, ControlAction action, string? value)
        {
            if (action != ControlAction.Press)
            {
                return false;
            }

            IsClicked = true;
            return true;
        }

        public override void Draw(Painter painter)
        {
            var theme = Theme.Current;
            var textColor = Look.State == ControlState.Disabled ? theme.DisabledButtonText : theme.Contrast;

            var fill = Look.State switch
            {
                ControlState.Hovered => theme.HoverAccent,
                ControlState.Pressed => theme.Accent,
                ControlState.Disabled => theme.DisabledButton,
                _ => theme.Border,
            };

            var content = painter.Frame(Place, fill, Look);
            painter.CenteredText(content, Text!, FontSize, textColor);
        }
    }

    /// <summary>Shows a button, as wide as the text. The text is cut with "..." when the space is too small.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="text">Text on one line, which is also the name for automation.</param>
    /// <param name="size">Font size.</param>
    /// <returns>Whether the user pressed the button.</returns>
    public static bool Button(this Ui ui, string text, TextSize size = TextSize.Normal, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var button = ui.Add<State>(Role.Button, text, file, line, new LayoutStyle { Padding = Theme.FramePadding });

        button.Text = ui.Fonts.Shape(text);
        button.FontSize = ui.Scale.ToFontPixels(Theme.GetFontSize(size));
        return button.IsClicked;
    }
}
