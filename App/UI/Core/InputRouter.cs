using System.Drawing;

namespace Source2Viewer.UI.Core;

/// <summary>
/// Passes each input of a <see cref="UiWindow"/> to a control, and detects clicks and hover.
/// Uses the places of the last shown build, because the user clicks on what is on the screen.
/// </summary>
/// <param name="ui">Builder of the window, with the controls of the last build.</param>
/// <param name="focus">Focus of the window.</param>
internal sealed class InputRouter(Ui ui, Focus focus)
{
    /// <summary>Interactive controls of the last shown build, in drawing order.</summary>
    private readonly List<Control> Shown = [];

    /// <summary>Pointer position in pixels of the window, or null while the pointer is elsewhere.</summary>
    private Point? Pointer;

    /// <summary>Control on which the left button was pressed and is still held, or null.</summary>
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

    /// <summary>Control under the pointer, or null. While the left button is held, only the pressed control counts.</summary>
    private Control? Hovered;

    /// <summary>Last press of the left button on <see cref="LastPressed"/>.</summary>
    private InputEvent LastPress;

    /// <summary>Control where another press makes a double click, or null.</summary>
    private Control? LastPressed;

    public PointerShape PointerShape => Hovered is { IsEnabled: true } ? Hovered.PointerShape : PointerShape.Arrow;

    /// <summary>Handles an input. A control that loses the focus by the input can return a result first.</summary>
    /// <param name="input">Input to handle.</param>
    /// <param name="control">Control that may have a result for the next build, or null.</param>
    /// <returns>False when <paramref name="control"/> only lost the focus, and the input has to be handled again after the build.</returns>
    public bool Handle(in InputEvent input, out Control? control)
    {
        control = null;

        switch (input.Kind)
        {
            case InputKind.PointerMoved:
                Pointer = input.Position;
                control = Send(Captured, input);
                return true;

            case InputKind.PointerLeft:
                Pointer = null;
                return true;

            case InputKind.ButtonPressed:
                Pointer = input.Position;
                focus.IsKeyboardUsed = false;
                return input.Button != MouseButton.Left || Press(input, out control);

            case InputKind.ButtonReleased:
                Pointer = input.Position;

                if (input.Button == MouseButton.Left)
                {
                    control = Release();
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
                Captured = null;
                control = Send(focus.Control, new InputEvent { Kind = InputKind.FocusLost });
                return true;

            default:
                throw new ArgumentOutOfRangeException(nameof(input));
        }
    }

    /// <summary>Passes an input to a control.</summary>
    /// <returns>The control when the input was used, or null.</returns>
    private Control? Send(Control? control, in InputEvent input) => control != null && control.OnInput(ui, input) ? control : null;

    /// <inheritdoc cref="Handle"/>
    private bool Press(in InputEvent input, out Control? control)
    {
        var pressed = FindUnderPointer();

        if (pressed == null || !ui.CanTakeInput(pressed))
        {
            control = null;
            return true;
        }

        if (pressed != focus.Control)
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
        focus.Set(pressed);
        pressed.OnInput(ui, input with { IsDoubleClick = isDoubleClick });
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

    private Control? Release()
    {
        var control = Captured;
        Captured = null;

        if (control == null || control != FindUnderPointer())
        {
            return null;
        }

        control.IsClicked = true;
        return control;
    }

    /// <summary>Offers the key to the control with the focus, before Space and Tab have their usual effect.</summary>
    /// <inheritdoc cref="Handle"/>
    private bool PressKey(in InputEvent input, out Control? control)
    {
        control = Send(focus.Control, input);

        if (control != null)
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

        if (Captured != null && Captured != Hovered)
        {
            Hovered = Captured.DragsOutside ? Captured : null;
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
        if (Pointer is not { } position)
        {
            return null;
        }

        for (var i = Shown.Count - 1; i >= 0; i--)
        {
            var control = Shown[i];

            if (control.Place.Contains(position) && control.Clip.Contains(position))
            {
                return control;
            }
        }

        return null;
    }
}
