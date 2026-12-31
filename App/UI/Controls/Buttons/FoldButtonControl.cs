using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Button that shows and hides other controls, with an arrow behind the text.</summary>
public static class FoldButtonControl
{
    private sealed class State : PressableControl
    {
        public static readonly LayoutStyle Style = new()
        {
            Arrangement = Arrangement.Row,
            Padding = Theme.FramePadding,
            Gap = Theme.SmallSpacing,
            AlignY = Alignment.Center,
        };

        public bool IsOpen { get; set; }

        public override bool? IsExpanded => IsOpen;

        public override PointerShape PointerShape => PointerShape.Hand;

        public override bool OnAction(Ui ui, ControlAction action, string? value)
        {
            if (action is not (ControlAction.Expand or ControlAction.Collapse))
            {
                return false;
            }

            var opens = action == ControlAction.Expand;
            return opens == IsOpen || Press(ui, isByKey: false);
        }

        public override void Draw(Painter painter) => painter.ButtonFrame(Place, Look, isOn: IsSelected);
    }

    /// <summary>Shows a button for controls that the view builds only while they are open.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="text">Text, which is also the name for automation.</param>
    /// <param name="isOpen">Whether the controls show, replaced after each press.</param>
    /// <param name="isOn">Whether the button stands out, because one of the controls is in use.</param>
    /// <returns>Whether the user pressed the button.</returns>
    public static bool FoldButton(this Ui ui, string text, ref bool isOpen, bool isOn = false, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var button = ui.Add<State>(Role.Button, text, file, line, State.Style);

        if (button.IsClicked)
        {
            isOpen = !isOpen;
        }

        button.IsOpen = isOpen;
        button.IsSelected = isOn;

        using (ui.Enter(button, file, line))
        {
            ItemText.Add(ui, text, TextSize.Normal).IsNeverCut = true;
            ItemArrow.Add(ui, isOpen, file, line);
        }

        return button.IsClicked;
    }
}
