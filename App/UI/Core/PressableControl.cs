namespace ValveResourceFormat.UI.Core;

/// <summary>Control that Enter and automation press like a click.</summary>
internal abstract class PressableControl : Control
{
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
}
