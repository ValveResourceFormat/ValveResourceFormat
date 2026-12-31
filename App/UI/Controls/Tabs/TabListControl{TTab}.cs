using System.Drawing;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Bar that has the focus for all tabs inside, and selects one with a key.</summary>
internal abstract class TabListControl<TTab> : Control where TTab : Control
{
    /// <summary>Tabs of the current build, in reading order.</summary>
    public List<TTab> Tabs { get; } = [];

    /// <summary>Index of the tab that a key selected, or null. Set only for the build that returns the result.</summary>
    public int? KeyTarget { get; private set; }

    /// <summary>Index of the selected tab, or -1 without tabs.</summary>
    public int SelectedIndex => Tabs.FindIndex(static tab => tab.IsSelected);

    public override bool TakesFocus => Tabs.Count > 0;

    public override Control FocusedPart => Tabs[SelectedIndex];

    public override bool TakesFocusAt(Point position) => false;

    public override bool IsInteractive => true;

    public override bool OnInput(Ui ui, in InputEvent input)
    {
        if (input is not { Kind: InputKind.KeyPressed, Modifiers: KeyModifiers.None })
        {
            return false;
        }

        KeyTarget = input.Key switch
        {
            Key.Left => (SelectedIndex + Tabs.Count - 1) % Tabs.Count,
            Key.Right => (SelectedIndex + 1) % Tabs.Count,
            Key.Home => 0,
            Key.End => Tabs.Count - 1,
            _ => null,
        };

        if (KeyTarget == null)
        {
            return false;
        }

        ui.Layers.Tooltip.FollowFocus(ui);
        return true;
    }

    public override void ClearResult() => KeyTarget = null;
}
