using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Choice in a <see cref="RadioGroup"/>. Derived classes look different.</summary>
internal abstract class RadioButton : PressableControl
{
    protected RadioGroup Group => (RadioGroup)Container!;

    /// <summary>Look with the focus ring of the group on the choice that is on.</summary>
    public ControlLook GroupLook => Look with { HasFocusRing = IsSelected && Group.Look.HasFocusRing };

    public override string? Value => IsSelected ? "true" : "false";

    public override bool TakesFocus => false;

    /// <summary>Adds the parts that show the choice. The text is the name of the button.</summary>
    public abstract void Build(Ui ui, string file, int line);

    /// <summary>Gives the focus to the group after a click.</summary>
    public override void OnClick(Ui ui, in InputEvent input)
    {
        base.OnClick(ui, input);
        Page!.LastFocused = Group;
        Page.FocusLast();
    }

    public override bool OnAction(Ui ui, ControlAction action, string? value) => action == ControlAction.Select && Press(ui, isByKey: false);
}
