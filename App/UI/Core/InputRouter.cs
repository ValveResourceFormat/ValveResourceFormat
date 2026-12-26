using System.Drawing;

namespace ValveResourceFormat.UI.Core;

/// <summary>
/// Passes each input of a <see cref="UiWindow"/> to a control, and detects clicks and hover.
/// Uses the places of the last shown build, because the user clicks on what is on the screen.
/// </summary>
/// <param name="ui">Builder of the window, with the controls of the last build.</param>
/// <param name="focus">Focus of the window.</param>
/// <param name="layers">Popup of the window.</param>
internal sealed class InputRouter(Ui ui, Focus focus, Layers layers)
{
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

    /// <summary>Whether the window takes no input of the mouse and keyboard, because a native dialog is open.</summary>
    public bool IsBlocked
    {
        get;
        set
        {
            field = value;
            ui.Pointer = null;
            focus.IsSpaceHeld = false;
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
                ui.Pointer = input.Position;
                layers.FollowPointer(FindUnderPointer());
                control = Send(Captured, input);
                return true;

            case InputKind.PointerLeft:
                ui.Pointer = null;
                layers.FollowPointer(null);
                return true;

            case InputKind.ButtonPressed:
                ui.Pointer = input.Position;
                focus.IsKeyboardUsed = false;
                return Press(input, out control);

            case InputKind.ButtonReleased:
                ui.Pointer = input.Position;

                if (input.Button == HeldButton)
                {
                    control = Release(input);
                }

                return true;

            case InputKind.KeyPressed:
                // Shift and Ctrl also belong to clicks
                focus.IsKeyboardUsed |= input.Key is not (Key.Shift or Key.Ctrl or Key.Alt);
                return PressKey(input, out control);

            case InputKind.KeyReleased:
                if (input.Key == Key.Space)
                {
                    control = ReleaseSpace();
                }

                return true;

            case InputKind.TextTyped:
            case InputKind.TextComposed:
            case InputKind.TextPasted:
                control = Send(focus.Control, input);
                return true;

            case InputKind.WindowActivated:
                ui.IsWindowActive = true;
                return true;

            case InputKind.WindowDeactivated:
                ui.IsWindowActive = false;
                focus.IsSpaceHeld = false;
                EndPress();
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

    /// <inheritdoc cref="Handle"/>
    private bool Press(in InputEvent input, out Control? control)
    {
        control = null;

        // While a control is held, the other buttons do nothing
        if (Captured != null && input.Button != HeldButton)
        {
            return true;
        }

        var pressed = FindUnderPointer();
        HeldButton = input.Button;
        PressedOn = pressed;

        if (pressed != layers.Opener && pressed is not { IsInPopup: true })
        {
            layers.Close();
        }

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

        return second.Time - first.Time <= settings.DoubleClickTime
            && second.Position.X >= area.Left && second.Position.X <= area.Right
            && second.Position.Y >= area.Top && second.Position.Y <= area.Bottom;
    }

    private Control? Release(in InputEvent input)
    {
        var pressed = Captured;
        var released = FindUnderPointer();
        var isDragged = released is { IsInPopup: true };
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

    /// <summary>Offers the key to the focused control, then to the shortcuts. Space and Tab have their usual effect after that.</summary>
    /// <inheritdoc cref="Handle"/>
    private bool PressKey(in InputEvent input, out Control? control)
    {
        if (layers.Opener != null)
        {
            control = null;

            if (input.Key == Key.Escape || ui.PressShortcut(input))
            {
                layers.Close();
            }

            return true;
        }

        layers.Close();
        control = Send(focus.Control, input);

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

            default:
                return true;
        }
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

    /// <summary>Releases the captured control when the last build removed, disabled or hid the control.</summary>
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

        Hovered = FindUnderPointer();

        if (HeldButton != null && Hovered != PressedOn && !layers.TakesDrag(Hovered))
        {
            Hovered = Captured is { DragsOutside: true } ? Captured : null;
        }
    }

    public ControlState GetState(Control control)
    {
        if (!control.IsEnabled)
        {
            return ControlState.Disabled;
        }

        var isHovered = control == Hovered;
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

            if (control.Place.Contains(position) && control.Clip.Contains(position) && !layers.Covers(control))
            {
                return control;
            }
        }

        return null;
    }
}
