using System.Drawing;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Control that has the focus for all parts inside, such as tabs, and selects one with a key.</summary>
internal abstract class ChoiceGroup<TPart> : Control where TPart : Control
{
    /// <summary>Parts of the current build, in reading order.</summary>
    public List<TPart> Parts { get; } = [];

    /// <summary>Index of the part that a key or automation selected, or null. Set only for the build that returns the result.</summary>
    public int? Target { get; protected set; }

    /// <summary>Index of the selected part, or -1 without parts.</summary>
    public int SelectedIndex => Parts.FindIndex(static part => part.IsSelected);

    public override bool TakesFocus => Parts.Count > 0;

    public override Control FocusedPart => Parts[SelectedIndex];

    public override bool TakesFocusAt(Point position) => false;

    public override bool IsInteractive => true;

    public override bool OnInput(Ui ui, in InputEvent input)
    {
        if (input is not { Kind: InputKind.KeyPressed, Modifiers: KeyModifiers.None })
        {
            return false;
        }

        Target = GetTarget(input.Key);

        if (Target == null)
        {
            return false;
        }

        ui.Layers.Tooltip.FollowFocus(ui);
        return true;
    }

    public override void ClearResult() => Target = null;

    /// <summary>Gets the index of the part that a key selects, or null for any other key. Left and Right go around the ends.</summary>
    protected virtual int? GetTarget(Key key) => key switch
    {
        Key.Left => (SelectedIndex + Parts.Count - 1) % Parts.Count,
        Key.Right => (SelectedIndex + 1) % Parts.Count,
        Key.Home => 0,
        Key.End => Parts.Count - 1,
        _ => null,
    };
}
