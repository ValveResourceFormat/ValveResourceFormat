using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Box that is checked or empty, with a text behind.</summary>
public static class CheckboxControl
{
    private sealed class State : PressableControl
    {
        public bool IsChecked { get; set; }

        public override string? Value => IsChecked ? "true" : "false";

        /// <summary>Handles Space with the press, so that the box shows the new state at once. Enter goes to the default button of a dialog.</summary>
        public override bool OnInput(Ui ui, in InputEvent input)
        {
            if (input.Kind != InputKind.KeyPressed || input.Key != Key.Space || input.Modifiers != KeyModifiers.None)
            {
                return false;
            }

            if (!input.IsRepeat)
            {
                Press(ui, isByKey: true);
            }

            return true;
        }

        public override bool OnAction(Ui ui, ControlAction action, string? value)
        {
            if (action != ControlAction.Set || !bool.TryParse(value, out var isChecked))
            {
                return false;
            }

            if (isChecked != IsChecked)
            {
                Press(ui, isByKey: false);
            }

            return true;
        }
    }

    /// <summary>Box before the text, with the look of the control around.</summary>
    private sealed class Box : Control
    {
        /// <summary>Width and height in pixels at 100% scale.</summary>
        private const int Size = 15;

        private const int Radius = 3;

        /// <summary>Width of the lines of the mark in pixels at 100% scale.</summary>
        private const int MarkWidth = 2;

        public static readonly LayoutStyle Style = new() { Width = Sizing.Fixed(Size), Height = Sizing.Fixed(Size), Padding = new Edges(Theme.SmallSpacing) };

        public override void Draw(Painter painter)
        {
            var checkbox = (State)Parent!;
            var look = checkbox.Look;

            if (checkbox.IsChecked)
            {
                DrawChecked(painter, look);
            }
            else
            {
                DrawEmpty(painter, look);
            }

            if (look.HasFocusRing)
            {
                painter.FocusFrame(Place, Radius);
            }
        }

        private void DrawEmpty(Painter painter, ControlLook look)
        {
            var theme = Theme.Current;

            var line = look.State switch
            {
                ControlState.Normal => theme.CheckBoxLine,
                ControlState.Disabled => theme.DisabledCheckBoxLine,
                _ => theme.HoveredCheckBoxLine,
            };

            var fill = look.IsHoveredOrPressed ? theme.HoveredCheckBox : theme.CheckBox;

            painter.Box(Place, fill, Radius);
            painter.Border(Place, line, radius: Radius);
        }

        private void DrawChecked(Painter painter, ControlLook look)
        {
            var theme = Theme.Current;

            var fill = look.State switch
            {
                ControlState.Normal => theme.Accent,
                ControlState.Disabled => theme.DisabledChecked,
                _ => theme.HoveredChecked,
            };

            var mark = look.State == ControlState.Disabled ? theme.DisabledCheckMark : Theme.CheckMark;

            painter.Box(Place, fill, Radius);
            painter.CheckMark(ContentPlace, painter.Scale.ToPixels(MarkWidth), mark);
        }
    }

    /// <summary>Shows a check box, as wide as the text or the sidebar around. The text is cut with "..." when the space is too small.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="text">Text behind the box, which is also the name for automation.</param>
    /// <param name="isChecked">Whether the box is checked, replaced after each change by the user.</param>
    /// <returns>Whether the user changed the box.</returns>
    public static bool Checkbox(this Ui ui, string text, ref bool isChecked, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var checkbox = ui.Add<State>(Role.Checkbox, text, file, line, new LayoutStyle
        {
            Arrangement = Arrangement.Row,
            Width = ui.WidthOfButton,
            Gap = Theme.Spacing,
            AlignY = Alignment.Center,
        });

        if (checkbox.IsClicked)
        {
            isChecked = !isChecked;
        }

        checkbox.IsChecked = isChecked;

        using (ui.Enter(checkbox, file, line))
        {
            ui.Add<Box>(Role.Icon, string.Empty, file, line, Box.Style);
            ItemText.Add(ui, text, TextSize.Normal).CutsMiddle = ItemText.IsPath(text);
        }

        return checkbox.IsClicked;
    }

    /// <inheritdoc cref="Checkbox(Ui, string, ref bool, string, int)"/>
    public static void Checkbox(this Ui ui, string text, IValue<bool> isChecked, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var value = isChecked.Value;

        if (ui.Checkbox(text, ref value, file, line))
        {
            isChecked.Set(value);
        }
    }
}
