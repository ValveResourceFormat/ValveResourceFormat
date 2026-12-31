using System.Drawing;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Core;

/// <summary>
/// Passes each input of a <see cref="UiWindow"/> to a control, and detects clicks and hover.
/// Uses the places of the last shown build, because the user clicks on what is on the screen.
/// </summary>
/// <param name="ui">Builder of the window, with the controls of the last build.</param>
/// <param name="focus">Focus of the window.</param>
/// <param name="layers">Dialogs, menu and tooltip of the window.</param>
internal sealed class InputRouter(Ui ui, Focus focus, Layers layers)
{
    /// <summary>Longest time between two events of one turn of the wheel.</summary>
    private static readonly TimeSpan TurnPause = TimeSpan.FromSeconds(0.5);

    private readonly MenuKeys MenuKeys = new(ui, focus, layers);

    /// <summary>Control that <see cref="HeldButton"/> presses, or null. Stays after <see cref="InterruptPress"/> until <see cref="ReleaseCaptured"/>.</summary>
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

    /// <summary>Whether the press on <see cref="Captured"/> gave the focus to that control.</summary>
    private bool HasMovedFocus;

    /// <summary>Control under the pointer at the press of <see cref="HeldButton"/>, or null for empty space.</summary>
    private Control? PressedOn;

    /// <summary>Control under the pointer, or null. While a button is held, only <see cref="PressedOn"/> and the controls of <see cref="Layers.TakesDrag"/> count.</summary>
    private Control? Hovered;

    /// <summary>Last press of a mouse button on a control.</summary>
    private InputEvent LastPress;

    /// <summary>Control that took <see cref="LastPress"/>, or null.</summary>
    private Control? LastPressed;

    /// <summary>Whether <see cref="LastPress"/> was the second one of a double click, so that the next press begins another one.</summary>
    private bool WasDoubleClick;

    /// <summary>Whether Alt is held and nothing else was pressed since.</summary>
    private bool IsAltAlone;

    /// <summary>Held key that a menu has used, or character key that a control has used, or null. The text of that key is dropped.</summary>
    private Key? UsedKey;

    /// <summary>Whether a menu has used <see cref="UsedKey"/>.</summary>
    private bool IsUsedByMenu;

    /// <summary>Whether the wheel has scrolled the open menu since the last key. The item under the resting pointer gets chosen then.</summary>
    private bool IsMenuScrolledByWheel;

    /// <summary>Area or number field that the wheel has turned last, or null.</summary>
    private Control? TurnedArea;

    /// <summary>Time of the last event of the wheel.</summary>
    private TimeSpan LastTurn;

    /// <summary>Pointer position at the start of the turn, in pixels of the window.</summary>
    private Point TurnStart;

    /// <summary>Interactive controls of the last shown build, in drawing order: <see cref="Control.IsRaised"/> ones at the end.</summary>
    public List<Control> Shown { get; } = [];

    /// <summary>Pointer position in pixels of the window while <see cref="HasNativeDialog"/>, or null while the pointer is elsewhere.</summary>
    private Point? BlockedPointer;

    /// <inheritdoc cref="UiWindow.HasNativeDialog"/>
    public bool HasNativeDialog
    {
        get;
        set
        {
            field = value;
            layers.Tooltip.Hide();
            focus.IsSpaceHeld = false;
            IsAltAlone = false;
            InterruptPress();

            if (value)
            {
                BlockedPointer = ui.Pointer;
                ui.Pointer = null;
            }
            else
            {
                ui.Pointer = BlockedPointer;
            }
        }
    }

    /// <summary>Whether the focused control gets typed text. An open menu covers the control, and an open dropdown searches the text in the list.</summary>
    public bool TakesText => !layers.IsActive || layers.Dropdown != null;

    public PointerShape PointerShape => Hovered is { IsEnabled: true } ? Hovered.PointerShape : PointerShape.Arrow;

    /// <summary>Handles an input. A control that loses the focus by the input can return a result first.</summary>
    public InputResult Handle(in InputEvent input)
    {
        if (HasNativeDialog && input.Kind is not (InputKind.WindowActivated or InputKind.WindowDeactivated))
        {
            FollowBlockedPointer(input);
            return default;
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
                    Send(layers.Dropdown, input);
                }

                return new InputResult(Send(Captured, input));

            case InputKind.PointerLeft:
                ui.Pointer = null;
                layers.FollowPointer(null);
                return default;

            case InputKind.ButtonPressed:
                ui.Pointer = input.Position;
                TurnedArea = null;
                focus.IsKeyboardUsed = false;
                IsAltAlone = false;
                HideTooltip();
                return Press(input);

            case InputKind.ButtonReleased:
                ui.Pointer = input.Position;

                return input.Button == HeldButton ? new InputResult(Release(input)) : default;

            case InputKind.WheelTurned:
                IsAltAlone = false;
                HideTooltip();

                UpdateTurnedArea(input);
                IsMenuScrolledByWheel = TurnedArea is { IsInPopup: true };
                return new InputResult(Send(TurnedArea, input));

            case InputKind.KeyPressed when input.PasteTarget != null:
                return new InputResult(SendAndShow(input.PasteTarget, input));

            case InputKind.KeyPressed:
                IsMenuScrolledByWheel = false;
                HideTooltip();

                // Modifiers also belong to clicks, and an unknown key can be a media key
                focus.IsKeyboardUsed |= input.Key is not (Key.Shift or Key.Ctrl or Key.Alt or Key.Other);
                TrackAlt(input);
                return PressKey(input);

            case InputKind.KeyReleased:
                if (input.Key == UsedKey)
                {
                    UsedKey = null;
                }

                if (Send(focus.Control, input) is { } released)
                {
                    return new InputResult(released);
                }

                return input.Key == Key.Alt && IsAltAlone ? PressBarKey() : default;

            case InputKind.TextTyped or InputKind.TextComposed when UsedKey != null:
                return default;

            case InputKind.TextTyped:
            case InputKind.TextComposed:
                return TakesText ? CreateKeyResult(SendAndShow(focus.Control, input)) : default;

            case InputKind.CloseRequested:
                // The system keeps F4 for itself, so the release of Alt would focus the menu bar
                IsAltAlone = false;
                return default;

            case InputKind.WindowActivated:
                ui.IsWindowActive = true;
                return default;

            case InputKind.WindowDeactivated:
                ui.IsWindowActive = false;
                focus.IsSpaceHeld = false;
                IsAltAlone = false;
                UsedKey = null;
                InterruptPress();

                if (ReleaseCaptured() is { } dropped)
                {
                    return new InputResult(dropped, IsRepeated: true);
                }

                HideTooltip();
                layers.Close();
                return new InputResult(Send(focus.Control, new InputEvent { Kind = InputKind.FocusLost }));

            default:
                throw new ArgumentOutOfRangeException(nameof(input));
        }
    }

    /// <summary>Creates the result of a key or text, which goes on after the build when the control <see cref="Control.PassesKeyOn"/>.</summary>
    /// <param name="control">Control that has used the input, or null.</param>
    private static InputResult CreateKeyResult(Control? control) => new(control, IsRepeated: control is { PassesKeyOn: true });

    /// <summary>Remembers the pointer for the end of <see cref="HasNativeDialog"/>. The first move after a native dialog can arrive before that.</summary>
    private void FollowBlockedPointer(in InputEvent input)
    {
        if (input.Kind == InputKind.PointerMoved)
        {
            BlockedPointer = input.Position;
        }
        else if (input.Kind == InputKind.PointerLeft)
        {
            BlockedPointer = null;
        }
    }

    /// <summary>Passes an input to a control, unless the control was removed, disabled or hidden.</summary>
    /// <returns>The control when the input was used, or null.</returns>
    private Control? Send(Control? control, in InputEvent input)
        => control != null && ui.CanTakeInput(control) && control.Send(ui, input) ? control : null;

    /// <summary>Passes a key or text to a control. Scrolls the focused control into view when the input was used.</summary>
    /// <inheritdoc cref="Send"/>
    private Control? SendAndShow(Control? control, in InputEvent input)
    {
        var used = Send(control, input);

        if (used != null && used == focus.Control)
        {
            ui.ScrollIntoView(used, isSmooth: !input.IsRepeat);
        }

        return used;
    }

    /// <summary>
    /// Passes a key that the focused control has not used outwards to the controls around, until one uses the key.
    /// After the focused control was removed or disabled, only the scroll areas and the dialog around get the key.
    /// </summary>
    /// <returns>Control that used the key, or null.</returns>
    private Control? SendOutwards(in InputEvent input)
    {
        for (var node = focus.Control?.Parent ?? focus.Start; node != null; node = node.Parent)
        {
            var getsKey = focus.Control != null || node is Control { Role: Role.ScrollArea or Role.Dialog };

            if (getsKey && Send(node as Control, input) is { } control)
            {
                return control;
            }
        }

        return null;
    }

    /// <inheritdoc cref="Handle"/>
    private InputResult Press(in InputEvent input)
    {
        // While a control is held, the other buttons do nothing
        if (Captured != null && input.Button != HeldButton)
        {
            return default;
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

        if (pressed is { MovesUnderPointer: true } && pressed != LastPressed && IsDoubleClick(LastPress, input))
        {
            // Measure the next press from this one, which also ignores a third quick press
            LastPress = input;
            pressed = null;
        }

        HeldButton = input.Button;
        PressedOn = pressed;

        if (pressed == null || !ui.CanTakeInput(pressed) || !pressed.TakesButton(input.Button))
        {
            return default;
        }

        // The middle button drags a number without the focus
        var takesFocus = input.Button != MouseButton.Middle && pressed.TakesFocusAt(input.Position);
        Control? changed = null;

        if (takesFocus && pressed != focus.Control)
        {
            changed = focus.Lose();
        }
        else if (pressed is { IsInPopup: false } and (PressableControl or { Role: Role.MenuItem }))
        {
            // A button that leaves the focus where it is has to see what the user has typed
            changed = focus.TakeChange();
        }

        if (changed != null)
        {
            return new InputResult(changed, IsRepeated: true);
        }

        var isDoubleClick = !WasDoubleClick && pressed == LastPressed && IsDoubleClick(LastPress, input);
        WasDoubleClick = isDoubleClick;
        LastPressed = pressed;
        LastPress = input;

        Captured = pressed;
        HasMovedFocus = takesFocus;

        if (takesFocus)
        {
            focus.Set(pressed);
        }

        if (pressed.OpensPopup)
        {
            // Don't wait for the release, which can choose an item of the menu
            pressed.Press(ui, isByKey: false);
            return default;
        }

        var isUsed = pressed.Send(ui, input with { IsDoubleClick = isDoubleClick });
        return new InputResult(isUsed ? pressed : null);
    }

    /// <summary>Whether two presses are close enough in time and place.</summary>
    private bool IsDoubleClick(in InputEvent first, in InputEvent second)
    {
        var settings = ui.InputSettings;
        var isInTime = second.Time - first.Time <= settings.DoubleClickTime;
        var isNearX = Math.Abs(second.Position.X - first.Position.X) <= ui.Scale.ToPixels(settings.DoubleClickSize.Width) / 2;
        var isNearY = Math.Abs(second.Position.Y - first.Position.Y) <= ui.Scale.ToPixels(settings.DoubleClickSize.Height) / 2;

        return first.Button == second.Button && isInTime && isNearX && isNearY;
    }

    private Control? Release(in InputEvent input)
    {
        var pressed = Captured;
        var released = FindUnderPointer(input.Button);
        var isDragged = pressed is { OpensPopup: true } && released is { IsInPopup: true };
        EndPress();

        if (Send(pressed, input) is { } dropped)
        {
            return dropped;
        }

        if (pressed == null || released == null)
        {
            return null;
        }

        var isPressedHere = released == pressed || isDragged;

        if (!isPressedHere || !ui.CanTakeInput(released))
        {
            return null;
        }

        if (!released.OpensPopup)
        {
            released.OnClick(ui, input);
        }

        return released;
    }

    /// <summary>Ends a press whose end the control hears by the input itself.</summary>
    private void EndPress()
    {
        InterruptPress();
        Captured = null;
    }

    /// <summary>Ends a press without an input for the control. <see cref="ReleaseCaptured"/> then tells the control.</summary>
    private void InterruptPress()
    {
        HeldButton = null;
        PressedOn = null;
    }

    /// <summary>Offers the key to the open menu, to the focused control, to the controls around, and then to the shortcuts. Tab has the usual effect after that.</summary>
    /// <inheritdoc cref="Handle"/>
    private InputResult PressKey(in InputEvent input)
    {
        if (input.Key == Key.Escape && Send(Captured, input) is { } dragged)
        {
            EndPress();
            return new InputResult(dragged);
        }

        if (input.IsRepeat && input.Key == UsedKey && IsUsedByMenu && !layers.IsActive)
        {
            // The key has closed the menu, and can only repeat a shortcut
            ui.PressShortcut(input);
            return default;
        }

        if (layers.IsActive && MenuKeys.Press(input, out var pressed))
        {
            UsedKey = input.Key;
            IsUsedByMenu = true;
            return CreateKeyResult(pressed);
        }

        layers.StopFollowing();
        var control = SendAndShow(focus.Control, input);
        var isText = control == null && focus.Control?.TakesText(input) == true;

        if (control == null && !isText)
        {
            control = SendOutwards(input);
        }

        // Space, even with Ctrl, and the number pad also send a text, which must not search in a list
        var sendsText = input.IsCharacter || input.Key == Key.Space;
        UsedKey = control != null && sendsText ? input.Key : null;
        IsUsedByMenu = false;

        if (control != null || isText)
        {
            return CreateKeyResult(control);
        }

        // An open menu has already chosen the keys that shortcuts get
        if (!layers.IsActive && ui.PressShortcut(input))
        {
            return default;
        }

        switch (input.Key)
        {
            case Key.Tab when !input.HasCommandModifier:
                if (focus.Lose() is { } changed)
                {
                    return new InputResult(changed, IsRepeated: true);
                }

                return new InputResult(focus.Move(isBackwards: input.Modifiers == KeyModifiers.Shift));

            case Key.F10 when input.Modifiers == KeyModifiers.None && !input.IsRepeat:
                return MenuKeys.FocusBar();

            default:
                return input.Modifiers == KeyModifiers.Alt && !input.IsRepeat ? MenuKeys.PressAccessKey(input) : default;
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
    private InputResult PressBarKey()
    {
        if (!layers.IsActive)
        {
            return MenuKeys.FocusBar();
        }

        layers.Close();
        return default;
    }

    /// <summary>
    /// Releases a captured control as <see cref="ReleaseCaptured"/> does.
    /// Then forgets the controls that the build left out, and updates the chosen item of a menu.
    /// </summary>
    /// <returns>Released control with a result for the next build, or null when done. Call again after that build.</returns>
    public Control? Update()
    {
        if (ReleaseCaptured() is { } released)
        {
            return released;
        }

        LastPressed = ui.KeepBuilt(LastPressed);
        TurnedArea = ui.KeepBuilt(TurnedArea);
        PressedOn = ui.KeepBuilt(PressedOn);
        MenuKeys.Update();
        return null;
    }

    /// <summary>
    /// Releases <see cref="Captured"/> after <see cref="InterruptPress"/>, or when that control takes no input any more.
    /// The same goes for a control that got the focus by the press and has lost it.
    /// </summary>
    /// <returns>Control with a result for the next build, or null.</returns>
    private Control? ReleaseCaptured()
    {
        if (Captured is not { } control)
        {
            return null;
        }

        var hasLostFocus = HasMovedFocus && !control.IsFocused;

        if (HeldButton != null && !hasLostFocus && ui.CanTakeInput(control))
        {
            return null;
        }

        Captured = null;

        // The view gets no result from a page that drops the last change
        var page = control.Page!;
        var canReturn = ui.IsBuilt(page.Root) || !page.DropsLastChange;

        // Not through Send, which leaves out a control that takes no input
        return control.Send(ui, new InputEvent { Kind = InputKind.FocusLost }) && canReturn ? control : null;
    }

    /// <summary>Remembers the controls of a shown build, and finds the one under the pointer at the new places.</summary>
    public void OnShown()
    {
        Shown.Clear();
        AddShown(isRaised: false);
        AddShown(isRaised: true);

        Hovered = FindTarget();

        // Outside of the menu, FollowPointer could close or switch the menu that is laid out already
        if (IsMenuScrolledByWheel && Hovered is { IsInPopup: true })
        {
            layers.FollowPointer(Hovered);
            Send(layers.Dropdown, new InputEvent { Kind = InputKind.PointerMoved, Position = ui.Pointer!.Value });
        }
    }

    private void AddShown(bool isRaised)
    {
        foreach (var node in ui.Nodes)
        {
            if (node is Control { IsInteractive: true, IsHidden: false } control && control.IsRaised == isRaised)
            {
                Shown.Add(control);
            }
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
        var isMenuOpen = layers.Menu != null;

        for (var i = nodes.Length - 1; i >= 0; i--)
        {
            if (nodes[i] is not Control { IsHidden: false } control || !control.IsAt(position))
            {
                continue;
            }

            var isInReach = control.IsInPopup == isMenuOpen && !layers.IsBehindDialog(control);

            if (isInReach && control.TooltipText.Length > 0)
            {
                return control;
            }
        }

        return null;
    }

    /// <summary>
    /// Finds the control for the wheel. <see cref="TurnedArea"/> stays the same when another area slides under the pointer.
    /// A pause, a click or a move of the pointer ends that.
    /// </summary>
    private void UpdateTurnedArea(in InputEvent input)
    {
        if (ui.Pointer is not { } position)
        {
            TurnedArea = null;
            return;
        }

        var dragDistance = ui.Scale.ToPixels(ui.InputSettings.DragDistance);
        var isResting = Math.Abs(position.X - TurnStart.X) <= dragDistance && Math.Abs(position.Y - TurnStart.Y) <= dragDistance;
        var goesOn = isResting && input.Time - LastTurn <= TurnPause && TurnedArea != null && TakesWheelAt(TurnedArea, position, input);

        if (!goesOn)
        {
            TurnedArea = FindWheelArea(position, input);
            TurnStart = position;
        }

        LastTurn = input.Time;
    }

    /// <summary>Finds the innermost control that takes the wheel at a position.</summary>
    private Control? FindWheelArea(Point position, in InputEvent input)
    {
        for (var i = Shown.Count - 1; i >= 0; i--)
        {
            if (TakesWheelAt(Shown[i], position, input))
            {
                return Shown[i];
            }
        }

        return null;
    }

    /// <summary>Whether the wheel at a position can scroll, zoom or change a control.</summary>
    private bool TakesWheelAt(Control control, Point position, in InputEvent input)
    {
        var zooms = control.ZoomsByWheel && input.Modifiers.HasFlag(KeyModifiers.Ctrl);
        return (control.TakesWheel || zooms) && control.Place.Contains(position) && control.Clip.Contains(position) && !layers.Covers(control);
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

            if (control.IsAt(position) && !layers.Covers(control))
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
