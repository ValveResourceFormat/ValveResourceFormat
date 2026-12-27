using System.Drawing;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Core;

/// <summary>
/// Passes each input of a <see cref="UiWindow"/> to a control, and detects clicks and hover.
/// Uses the places of the last shown build, because the user clicks on what is on the screen.
/// </summary>
/// <param name="ui">Builder of the window, with the controls of the last build.</param>
/// <param name="focus">Focus of the window.</param>
/// <param name="layers">Menu and tooltip of the window.</param>
internal sealed class InputRouter(Ui ui, Focus focus, Layers layers)
{
    private readonly MenuKeys MenuKeys = new(ui, focus, layers);

    /// <summary>Interactive controls of the last shown build, in drawing order.</summary>
    private readonly List<Control> Shown = [];

    /// <summary>Control that <see cref="HeldButton"/> presses, or null.</summary>
    private Control? Captured
    {
        get;
        set
        {
            field?.IsHeld = false;
            field = value;
            field?.IsHeld = true;
        }
    }

    /// <summary>Mouse button of the last press, or null after the release.</summary>
    private MouseButton? HeldButton;

    /// <summary>Control under the pointer at the press of <see cref="HeldButton"/>, or null for empty space.</summary>
    private Control? PressedOn;

    /// <summary>Control under the pointer, or null. While a button is held, only <see cref="PressedOn"/> and the controls of <see cref="Layers.TakesDrag"/> count.</summary>
    private Control? Hovered;

    /// <summary>Last press on <see cref="LastPressed"/>.</summary>
    private InputEvent LastPress;

    /// <summary>Control where another press makes a double click, or null.</summary>
    private Control? LastPressed;

    /// <summary>Whether Alt is held and nothing else was pressed since.</summary>
    private bool IsAltAlone;

    /// <summary>Held key that a menu has used, or null. No field may get the text of that key, also not when the menu is closed.</summary>
    private Key? KeyOfMenu;

    /// <summary>Whether the wheel has scrolled the open menu since the last key. The item under the resting pointer gets chosen then.</summary>
    private bool IsMenuScrolledByWheel;

    /// <summary>Whether the window takes no input of the mouse and keyboard, because a native dialog is open.</summary>
    public bool IsBlocked
    {
        get;
        set
        {
            field = value;
            layers.Tooltip.Hide();
            ui.Pointer = null;
            ui.PasteTarget = null;
            focus.IsSpaceHeld = false;
            IsAltAlone = false;
            EndPress();
        }
    }

    public PointerShape PointerShape => Hovered is { IsEnabled: true } ? Hovered.PointerShape : PointerShape.Arrow;

    /// <summary>Handles an input. A control that loses the focus by the input can return a result first.</summary>
    /// <param name="input">Input to handle.</param>
    /// <param name="control">Control that may have a result for the next build, or null.</param>
    /// <returns>False when <paramref name="control"/> only lost the focus, and the input has to be handled again after the build.</returns>
    public bool Handle(in InputEvent input, out Control? control)
    {
        control = null;

        if (IsBlocked && input.Kind is not (InputKind.WindowActivated or InputKind.WindowDeactivated))
        {
            return true;
        }

        switch (input.Kind)
        {
            case InputKind.PointerMoved:
                var hasMoved = input.Position != ui.Pointer;
                ui.Pointer = input.Position;

                // A change of the window repeats the position of a resting pointer
                if (hasMoved)
                {
                    layers.FollowPointer(FindTarget());
                }

                control = Send(Captured, input);
                return true;

            case InputKind.PointerLeft:
                ui.Pointer = null;
                layers.FollowPointer(null);
                return true;

            case InputKind.ButtonPressed:
                ui.Pointer = input.Position;
                focus.IsKeyboardUsed = false;
                IsAltAlone = false;
                HideTooltip();
                return Press(input, out control);

            case InputKind.ButtonReleased:
                ui.Pointer = input.Position;

                if (input.Button == HeldButton)
                {
                    control = Release(input);
                }

                return true;

            case InputKind.WheelTurned:
                IsAltAlone = false;
                HideTooltip();

                var area = FindAreaUnderPointer();
                IsMenuScrolledByWheel = area is { IsInPopup: true };

                // Scrolling is no result for the view
                area?.Send(ui, input);
                return true;

            case InputKind.KeyPressed:
                IsMenuScrolledByWheel = false;
                HideTooltip();

                // Modifiers also belong to clicks, and an unknown key can be a media key
                focus.IsKeyboardUsed |= input.Key is not (Key.Shift or Key.Ctrl or Key.Alt or Key.Other);
                TrackAlt(input);
                return PressKey(input, out control);

            case InputKind.KeyReleased:
                if (input.Key == KeyOfMenu)
                {
                    KeyOfMenu = null;
                }

                if (input.Key == Key.Space)
                {
                    control = ReleaseSpace();
                }
                else if (input.Key == Key.Alt && IsAltAlone)
                {
                    return PressBarKey(out control);
                }

                return true;

            case InputKind.TextTyped:
            case InputKind.TextComposed:
                control = KeyOfMenu == null ? Send(focus.Control, input) : null;
                return true;

            case InputKind.TextPasted:
                control = Paste(input);
                return true;

            case InputKind.WindowActivated:
                ui.IsWindowActive = true;
                return true;

            case InputKind.WindowDeactivated:
                ui.IsWindowActive = false;
                focus.IsSpaceHeld = false;
                IsAltAlone = false;
                KeyOfMenu = null;
                EndPress();
                HideTooltip();
                layers.Close();
                control = Send(focus.Control, new InputEvent { Kind = InputKind.FocusLost });
                return true;

            default:
                throw new ArgumentOutOfRangeException(nameof(input));
        }
    }

    /// <summary>Passes an input to a control.</summary>
    /// <returns>The control when the input was used, or null.</returns>
    private Control? Send(Control? control, in InputEvent input) => control != null && control.Send(ui, input) ? control : null;

    /// <summary>
    /// Passes a key to the focused control, and then outwards to the controls around until one uses the key.
    /// After the focused control was removed or disabled, only the scroll areas around get the key.
    /// </summary>
    /// <returns>Control that used the key, or null.</returns>
    private Control? SendKey(in InputEvent input)
    {
        for (var node = focus.Control ?? focus.Start; node != null; node = node.Parent)
        {
            var getsKey = focus.Control != null || node is ScrollArea;

            if (getsKey && node is Control control && ui.CanTakeInput(control) && control.Send(ui, input))
            {
                return control;
            }
        }

        return null;
    }

    /// <summary>Passes a pasted text to the field whose menu has asked for the text, or to the focused control.</summary>
    private Control? Paste(in InputEvent input)
    {
        var target = ui.PasteTarget ?? focus.Control;
        ui.PasteTarget = null;

        return target != null && ui.CanTakeInput(target) ? Send(target, input) : null;
    }

    /// <inheritdoc cref="Handle"/>
    private bool Press(in InputEvent input, out Control? control)
    {
        control = null;

        // While a control is held, the other buttons do nothing
        if (Captured != null && input.Button != HeldButton)
        {
            return true;
        }

        var pressed = FindUnderPointer(input.Button);

        if (pressed == null || (pressed != layers.Opener && !pressed.IsInPopup))
        {
            layers.Close();

            if (input.Button == MouseButton.Right)
            {
                // Open the menu of the control that the closed menu has covered
                pressed = FindUnderPointer(input.Button);
            }
        }

        // The first press of a double click can show the close button of a tab under the pointer
        if (LastPressed != null && pressed is { IsPartOfParent: true } && pressed.Parent == LastPressed && IsDoubleClick(LastPress, input))
        {
            pressed = LastPressed;
        }

        HeldButton = input.Button;
        PressedOn = pressed;

        if (pressed == null || !ui.CanTakeInput(pressed) || !pressed.TakesButton(input.Button))
        {
            return true;
        }

        if (pressed.TakesFocusOnPress && pressed != focus.Control)
        {
            control = focus.Lose();

            if (control != null)
            {
                return false;
            }
        }

        var isDoubleClick = pressed == LastPressed && IsDoubleClick(LastPress, input);
        LastPressed = isDoubleClick ? null : pressed;
        LastPress = input;

        Captured = pressed;

        if (pressed.TakesFocusOnPress)
        {
            focus.Set(pressed);
        }

        pressed.Send(ui, input with { IsDoubleClick = isDoubleClick });
        control = pressed;
        return true;
    }

    /// <summary>Whether two presses are close enough in time and place.</summary>
    private bool IsDoubleClick(in InputEvent first, in InputEvent second)
    {
        var settings = ui.InputSettings;
        var area = new Rectangle(first.Position, Size.Empty);
        area.Inflate(ui.Scale.ToPixels(settings.DoubleClickSize.Width) / 2, ui.Scale.ToPixels(settings.DoubleClickSize.Height) / 2);

        return first.Button == second.Button
            && second.Time - first.Time <= settings.DoubleClickTime
            && second.Position.X >= area.Left && second.Position.X <= area.Right
            && second.Position.Y >= area.Top && second.Position.Y <= area.Bottom;
    }

    private Control? Release(in InputEvent input)
    {
        var pressed = Captured;
        var released = FindUnderPointer(input.Button);
        var isDragged = pressed is { OpensPopup: true } && released is { IsInPopup: true };
        EndPress();

        if (pressed == null || released == null || !ui.CanTakeInput(released) || (released != pressed && !isDragged))
        {
            return null;
        }

        released.OnClick(input);
        return released;
    }

    private void EndPress()
    {
        HeldButton = null;
        PressedOn = null;
        Captured = null;
    }

    /// <summary>Offers the key to the focused control, to the controls around, and then to the shortcuts. Space and Tab have their usual effect after that.</summary>
    /// <inheritdoc cref="Handle"/>
    private bool PressKey(in InputEvent input, out Control? control)
    {
        control = null;

        if (input.IsRepeat && input.Key == KeyOfMenu && !layers.IsActive)
        {
            // The key has closed the menu, and can only repeat a shortcut
            ui.PressShortcut(input);
            return true;
        }

        if (layers.IsActive && MenuKeys.Press(input, out control))
        {
            KeyOfMenu = input.Key;
            return true;
        }

        KeyOfMenu = null;
        layers.StopFollowing();
        control = SendKey(input);

        if (control != null || ui.PressShortcut(input))
        {
            return true;
        }

        switch (input.Key)
        {
            case Key.Space when input.Modifiers == KeyModifiers.None && !input.IsRepeat:
                focus.IsSpaceHeld = focus.Control != null;
                control = focus.Control;
                return true;

            case Key.Tab when (input.Modifiers & ~KeyModifiers.Shift) == 0:
                control = focus.Lose();

                if (control != null)
                {
                    return false;
                }

                control = focus.Move(isBackwards: input.Modifiers == KeyModifiers.Shift);
                return true;

            case Key.F10 when input.Modifiers == KeyModifiers.None && !input.IsRepeat:
                return MenuKeys.FocusBar(out control);

            default:
                if (input.Modifiers == KeyModifiers.Alt && !input.IsRepeat)
                {
                    control = MenuKeys.PressAccessKey(input);
                }

                return true;
        }
    }

    /// <summary>Notes whether Alt was pressed without any other key. Windows repeats the press of a held Alt.</summary>
    private void TrackAlt(in InputEvent input)
    {
        if (input.Key != Key.Alt)
        {
            IsAltAlone = false;
        }
        else if (!input.IsRepeat)
        {
            IsAltAlone = (input.Modifiers & ~KeyModifiers.Alt) == 0;
        }
    }

    /// <summary>Gives the focus to the menu bar, or leaves the menu bar and open menus.</summary>
    /// <inheritdoc cref="Handle"/>
    private bool PressBarKey(out Control? control)
    {
        if (!layers.IsActive)
        {
            return MenuKeys.FocusBar(out control);
        }

        control = null;
        layers.Close();
        return true;
    }

    private Control? ReleaseSpace()
    {
        if (!focus.IsSpaceHeld)
        {
            return null;
        }

        focus.IsSpaceHeld = false;
        focus.Control!.IsClicked = true;
        return focus.Control;
    }

    /// <summary>Releases the captured control when the last build removed, disabled or hid the control. Then updates the chosen item of a menu.</summary>
    public void Update()
    {
        if (Captured != null && !ui.CanTakeInput(Captured))
        {
            Captured = null;
        }

        if (LastPressed != null && !ui.IsBuilt(LastPressed))
        {
            LastPressed = null;
        }

        MenuKeys.Update();
    }

    /// <summary>Remembers the controls of a shown build, and finds the one under the pointer at the new places.</summary>
    public void OnShown()
    {
        Shown.Clear();

        foreach (var node in ui.Nodes)
        {
            if (node is Control { IsInteractive: true, IsHidden: false } control)
            {
                Shown.Add(control);
            }
        }

        Hovered = FindTarget();

        // Outside of the menu, FollowPointer could close or switch the menu that is laid out already
        if (IsMenuScrolledByWheel && Hovered is { IsInPopup: true })
        {
            layers.FollowPointer(Hovered);
        }
    }

    /// <summary>Tells the tooltip which control is under the pointer, unless a button is held.</summary>
    public void UpdateTooltip()
    {
        if (HeldButton != null)
        {
            return;
        }

        layers.Tooltip.FollowPointer(ui, FindTooltipOwner());

        if (FindUnderPointer() is { TitleBarPart: not TitleBarPart.Control })
        {
            // The system shows a tooltip of its own there, also while a control has the focus
            layers.Tooltip.Hide();
        }
    }

    /// <summary>
    /// Hides the tooltip until the pointer goes to another control.
    /// Finds the control under the pointer first, after moves of the same frame.
    /// </summary>
    private void HideTooltip()
    {
        UpdateTooltip();
        layers.Tooltip.Hide();
    }

    /// <summary>Finds the innermost control under the pointer with a tooltip, also a disabled one or a label. An open menu leaves out all controls outside.</summary>
    private Control? FindTooltipOwner()
    {
        if (ui.Pointer is not { } position)
        {
            return null;
        }

        var nodes = ui.Nodes;

        for (var i = nodes.Length - 1; i >= 0; i--)
        {
            if (nodes[i] is Control { IsHidden: false } control
                && control.IsInPopup == (layers.Menu != null)
                && control.PointerPlace.Contains(position)
                && control.Clip.Contains(position)
                && control.TooltipText.Length > 0)
            {
                return control;
            }
        }

        return null;
    }

    /// <summary>Finds the innermost area under the pointer that can scroll.</summary>
    private ScrollArea? FindAreaUnderPointer()
    {
        if (ui.Pointer is not { } position)
        {
            return null;
        }

        for (var i = Shown.Count - 1; i >= 0; i--)
        {
            if (Shown[i] is ScrollArea { CanScroll: true } area && area.Place.Contains(position) && area.Clip.Contains(position) && !layers.Covers(area))
            {
                return area;
            }
        }

        return null;
    }

    /// <summary>Finds the control under the pointer that can react there. A held button leaves out most controls.</summary>
    private Control? FindTarget()
    {
        var control = HeldButton is { } button ? FindUnderPointer(button) : FindUnderPointer();

        // A tab stays highlighted when the pointer goes there from the pressed close button
        var isAroundPressed = PressedOn is { IsPartOfParent: true } && PressedOn.Parent == control;

        if (HeldButton == null || control == PressedOn || isAroundPressed || layers.TakesDrag(PressedOn, control))
        {
            return control;
        }

        return Captured is { DragsOutside: true } ? Captured : null;
    }

    public ControlState GetState(Control control)
    {
        if (!control.IsEnabled)
        {
            return ControlState.Disabled;
        }

        // A key can choose another item than the one under the pointer
        var isItem = control.Role == Role.MenuItem && layers.IsActive && control != layers.Opener;
        var isHovered = isItem ? control.IsChosenItem : control == Hovered;
        var isSpaceHeld = control == focus.Control && focus.IsSpaceHeld;

        if (isSpaceHeld || (isHovered && control.IsHeld))
        {
            return ControlState.Pressed;
        }

        return isHovered ? ControlState.Hovered : ControlState.Normal;
    }

    /// <summary>Finds the topmost control under the pointer, also a disabled one.</summary>
    private Control? FindUnderPointer()
    {
        if (ui.Pointer is not { } position)
        {
            return null;
        }

        for (var i = Shown.Count - 1; i >= 0; i--)
        {
            var control = Shown[i];

            if (control.PointerPlace.Contains(position) && control.Clip.Contains(position) && !layers.Covers(control))
            {
                return control;
            }
        }

        return null;
    }

    /// <summary>
    /// Finds the control under the pointer that gets a mouse button.
    /// On the close button of a tab, the tab gets the right and middle button.
    /// </summary>
    private Control? FindUnderPointer(MouseButton button)
    {
        var control = FindUnderPointer();

        if (control is { IsPartOfParent: true } && !control.TakesButton(button))
        {
            return control.Parent as Control;
        }

        return control;
    }
}
