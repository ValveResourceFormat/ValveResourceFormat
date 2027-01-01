using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Box that is checked or empty, with a text behind.</summary>
public static class CheckboxControl
{
    /// <summary>State of a check box. A derived class looks different.</summary>
    internal class State : PressableControl
    {
        public bool IsChecked { get; private set; }

        /// <summary>Changes the box after a press, and shows whether it is checked.</summary>
        /// <param name="isChecked">Whether the box is checked, replaced after each press.</param>
        /// <returns>Whether the user pressed the control.</returns>
        public bool Update(ref bool isChecked)
        {
            if (IsClicked)
            {
                isChecked = !isChecked;
            }

            IsChecked = isChecked;
            return IsClicked;
        }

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
        public override void Draw(Painter painter)
        {
            var checkbox = (State)Parent!;
            ItemBox.Draw(painter, Place, checkbox.Look, checkbox.IsChecked);
        }
    }

    /// <summary>Shows a check box, as wide as the text or the sidebar around. The text is cut with "..." when the space is too small.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="text">Text behind the box, which is also the name for automation.</param>
    /// <param name="isChecked">Whether the box is checked, replaced after each change by the user.</param>
    /// <param name="fillsRow">Whether the check box takes the free width of a row, where a click beside the text also counts.</param>
    /// <returns>Whether the user changed the box.</returns>
    public static bool Checkbox(this Ui ui, string text, ref bool isChecked, bool fillsRow = false, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var checkbox = ui.Add<State>(Role.Checkbox, text, file, line, new LayoutStyle
        {
            Arrangement = Arrangement.Row,
            Width = fillsRow ? Sizing.Grow : ui.WidthOfButton,
            Gap = Theme.Spacing,
            AlignY = Alignment.Center,
        });

        var isChanged = checkbox.Update(ref isChecked);

        using (ui.Enter(checkbox, file, line))
        {
            ui.Add<Box>(Role.Icon, string.Empty, file, line, ItemBox.Style);
            var item = ItemText.Add(ui, text, TextSize.Normal);
            item.Cut = ItemText.GetCut(text);
            item.IsCutLast = !fillsRow;
            item.CanVanish = true;
        }

        return isChanged;
    }

    /// <inheritdoc cref="Checkbox(Ui, string, ref bool, bool, string, int)"/>
    public static void Checkbox(this Ui ui, string text, IValue<bool> isChecked, bool fillsRow = false, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var value = isChecked.Value;

        if (ui.Checkbox(text, ref value, fillsRow, file, line))
        {
            isChecked.Set(value);
        }
    }
}
