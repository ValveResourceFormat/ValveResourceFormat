using System.Drawing;

namespace ValveResourceFormat.UI.Core;

/// <summary>Control that returns to the view whether the user pressed it, such as a button.</summary>
internal abstract class PressableControl : Control
{
    /// <summary>Whether the user pressed the control. True only in the build with that input.</summary>
    public bool IsClicked { get; private set; }

    /// <summary>Whether a click gives the focus to the main control of the page. In a toolbar, a key that presses the button does too.</summary>
    public bool FocusesMain { get; set; }

    public override bool IsInteractive => true;

    public override bool TakesFocusAt(Point position) => !IsInToolbar && base.TakesFocusAt(position);

    /// <summary>Switches a toggle after a press, and shows whether it is on.</summary>
    /// <param name="isOn">Whether the toggle is on, replaced after each press.</param>
    /// <returns>Whether the user pressed the control.</returns>
    public bool Toggle(ref bool isOn)
    {
        if (IsClicked)
        {
            isOn = !isOn;
        }

        Role = Role.Toggle;
        IsSelected = isOn;
        return IsClicked;
    }

    public override bool Press(Ui ui, bool isByKey)
    {
        IsClicked = true;
        return true;
    }

    public override bool OnInput(Ui ui, in InputEvent input)
    {
        switch (input.Kind)
        {
            case InputKind.KeyPressed when input.Key == Key.Enter && !input.HasCommandModifier:
                if (!input.IsRepeat)
                {
                    Press(ui, isByKey: true);
                }

                return true;

            // Only the focused control gets the release
            case InputKind.KeyPressed when IsFocused && input.Key == Key.Space && input.Modifiers == KeyModifiers.None:
                // A repeat can come from a press that another control got
                ui.Focus.IsSpaceHeld |= !input.IsRepeat;
                return true;

            case InputKind.KeyReleased when input.Key == Key.Space && ui.Focus.IsSpaceHeld:
                ui.Focus.IsSpaceHeld = false;
                Press(ui, isByKey: true);
                return true;

            default:
                return false;
        }
    }

    public override void ClearResult() => IsClicked = false;
}
