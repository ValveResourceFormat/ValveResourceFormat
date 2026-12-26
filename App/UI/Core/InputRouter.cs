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
    private Control? Captured;

    /// <summary>Control under the pointer, or null. While the left button is held, only the pressed control counts.</summary>
    private Control? Hovered;

    public PointerShape PointerShape => Hovered is { IsEnabled: true } ? PointerShape.Hand : PointerShape.Arrow;

    /// <summary>Handles an input.</summary>
    /// <returns>Control that used the input and may have a result for the next build, or null.</returns>
    public Control? Handle(in InputEvent input)
    {
        switch (input.Kind)
        {
            case InputKind.PointerMoved:
                Pointer = input.Position;
                return null;

            case InputKind.PointerLeft:
                Pointer = null;
                return null;

            case InputKind.ButtonPressed:
                Pointer = input.Position;
                focus.IsKeyboardUsed = false;
                return input.Button == MouseButton.Left ? Press() : null;

            case InputKind.ButtonReleased:
                Pointer = input.Position;
                return input.Button == MouseButton.Left ? Release() : null;

            case InputKind.KeyPressed:
                focus.IsKeyboardUsed = true;
                return PressKey(input);

            case InputKind.KeyReleased:
                return input.Key == Key.Space ? ReleaseSpace() : null;

            case InputKind.WindowActivated:
                focus.IsWindowActive = true;
                return null;

            case InputKind.WindowDeactivated:
                focus.IsWindowActive = false;
                focus.IsSpaceHeld = false;
                Captured = null;
                return null;

            default:
                throw new ArgumentOutOfRangeException(nameof(input));
        }
    }

    private Control? Press()
    {
        var control = FindUnderPointer();

        if (control == null || !ui.CanTakeInput(control))
        {
            return null;
        }

        Captured = control;
        focus.Set(control);
        return control;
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
    private Control? PressKey(in InputEvent input)
    {
        var control = focus.Control;

        if (control != null && control.OnInput(input))
        {
            return control;
        }

        switch (input.Key)
        {
            case Key.Space when control != null && input.Modifiers == KeyModifiers.None && !input.IsRepeat:
                focus.IsSpaceHeld = true;
                return control;

            case Key.Tab when (input.Modifiers & ~KeyModifiers.Shift) == 0:
                return focus.Move(isBackwards: input.Modifiers == KeyModifiers.Shift);

            default:
                return null;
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

    /// <summary>Releases the captured control when the last build removed or disabled it.</summary>
    public void Update()
    {
        if (Captured != null && !ui.CanTakeInput(Captured))
        {
            Captured = null;
        }
    }

    /// <summary>Remembers the controls of a shown build, and finds the one under the pointer at the new places.</summary>
    public void OnShown()
    {
        Shown.Clear();

        foreach (var node in ui.Nodes)
        {
            if (node is Control { IsInteractive: true } control)
            {
                Shown.Add(control);
            }
        }

        Hovered = FindUnderPointer();

        if (Captured != null && Captured != Hovered)
        {
            Hovered = null;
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

        if (isSpaceHeld || (isHovered && control == Captured))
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
