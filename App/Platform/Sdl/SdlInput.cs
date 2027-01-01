using System.Drawing;
using SDL;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Platform;

/// <summary>Converts SDL events to the input of a window. Main thread only, because SDL frees the text of an event with the next event.</summary>
internal static class SdlInput
{
    private const SDL_MouseButtonFlags DraggingButtons =
        SDL_MouseButtonFlags.SDL_BUTTON_LMASK | SDL_MouseButtonFlags.SDL_BUTTON_MMASK | SDL_MouseButtonFlags.SDL_BUTTON_RMASK;

    /// <summary>Queues the input of an event in the window. A key that pastes gets the text of the clipboard.</summary>
    /// <param name="e">Event for the window.</param>
    /// <param name="held">Modifier keys that are held, for the mouse.</param>
    /// <param name="window">Window that gets the input.</param>
    /// <param name="readClipboard">Callback that reads the text of the clipboard.</param>
    public static void Send(in SDL_Event e, SDL_Keymod held, PlatformWindow window, Func<string> readClipboard)
    {
        // Ignore older events of SDL, which would move the pointer away from the title bar
        if (window.IsPointerOnTitleBar && e.Type is SDL_EventType.SDL_EVENT_MOUSE_MOTION or SDL_EventType.SDL_EVENT_WINDOW_MOUSE_LEAVE)
        {
            return;
        }

        if (Convert(e, held, window) is not { } input)
        {
            return;
        }

        // SDL reports a position that nobody sees while the pointer is hidden
        if (window.HeldPointer is { } place && input.Kind is InputKind.PointerMoved or InputKind.ButtonPressed or InputKind.ButtonReleased)
        {
            input = input with { Position = place };
        }

        // SDL reports a position on the title bar when the window is activated, also on the edge over a button
        if (!window.IsPointerOnTitleBar && IsOnTitleBar(e, input, window))
        {
            input = input with { Position = PlatformWindow.Outside };
        }

        if (IsDrag(e) && window.FindScreenEdge != null)
        {
            input = input with { ScreenEdge = window.FindScreenEdge(input.Position) };
        }

        input = input with { Time = TimeSpan.FromMicroseconds(e.common.timestamp / 1000) };

        // Read the clipboard here, so that the text can't arrive after the focus has moved
        if (IsPaste(input))
        {
            input = input with { Text = readClipboard() };
        }

        window.AddInput(input);
    }

    /// <summary>Whether a mouse event is on a part of the title bar that the system handles. A drag from the content goes on there.</summary>
    private static bool IsOnTitleBar(in SDL_Event e, in InputEvent input, PlatformWindow window)
    {
        if (input.Kind is not (InputKind.PointerMoved or InputKind.ButtonPressed or InputKind.ButtonReleased))
        {
            return false;
        }

        if (IsDrag(e))
        {
            return false;
        }

        return window.IsFrame?.Invoke(input.Position) ?? window.FindInTitleBar(input.Position) is not (TitleBarPart.None or TitleBarPart.Control);
    }

    /// <summary>Whether an event is a move with a held button. The buttons at the side of a mouse drag nothing.</summary>
    private static bool IsDrag(in SDL_Event e) => e.Type == SDL_EventType.SDL_EVENT_MOUSE_MOTION && (e.motion.state & DraggingButtons) != 0;

    private static bool IsPaste(in InputEvent input) => input is
    { Kind: InputKind.KeyPressed, Key: Key.V, Modifiers: KeyModifiers.Ctrl }
    or { Kind: InputKind.KeyPressed, Key: Key.Insert, Modifiers: KeyModifiers.Shift };

    /// <summary>Converts an event, or returns null for an event that no window handles.</summary>
    private static InputEvent? Convert(in SDL_Event e, SDL_Keymod held, PlatformWindow window)
    {
        var hasAltGr = window.HasAltGr;
        var density = window.PixelDensity;

        switch (e.Type)
        {
            case SDL_EventType.SDL_EVENT_MOUSE_MOTION:
                return new InputEvent
                {
                    Kind = InputKind.PointerMoved,
                    Position = ToPoint(e.motion.x, e.motion.y, density),
                    Distance = new Vector2(e.motion.xrel, e.motion.yrel),
                    IsTouch = e.motion.which is SDL3.SDL_TOUCH_MOUSEID or SDL3.SDL_PEN_MOUSEID,
                    Modifiers = ToModifiers(held, hasAltGr),
                };

            case SDL_EventType.SDL_EVENT_WINDOW_MOUSE_LEAVE:
                return new InputEvent { Kind = InputKind.PointerLeft };

            case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN:
                return ConvertButton(e.button, InputKind.ButtonPressed, ToModifiers(held, hasAltGr), density);

            case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP:
                return ConvertButton(e.button, InputKind.ButtonReleased, ToModifiers(held, hasAltGr), density);

            case SDL_EventType.SDL_EVENT_MOUSE_WHEEL:
                return new InputEvent
                {
                    Kind = InputKind.WheelTurned,
                    Wheel = new Vector2(e.wheel.x, e.wheel.y),
                    Modifiers = ToModifiers(held, hasAltGr),
                };

            case SDL_EventType.SDL_EVENT_KEY_DOWN:
                return ConvertKey(e.key, InputKind.KeyPressed, ToModifiers(e.key.mod, hasAltGr));

            // SDL releases held keys before the window loses the focus, without a scan code.
            // Ignore such a release, or Space would press a button.
            case SDL_EventType.SDL_EVENT_KEY_UP when e.key.raw != 0:
                return ConvertKey(e.key, InputKind.KeyReleased, ToModifiers(e.key.mod, hasAltGr));

            case SDL_EventType.SDL_EVENT_TEXT_INPUT:
                return new InputEvent { Kind = InputKind.TextTyped, Text = e.text.GetText() ?? string.Empty };

            case SDL_EventType.SDL_EVENT_TEXT_EDITING:
                return ConvertComposition(e.edit);

            case SDL_EventType.SDL_EVENT_WINDOW_FOCUS_GAINED:
                return new InputEvent { Kind = InputKind.WindowActivated };

            case SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST:
                return new InputEvent { Kind = InputKind.WindowDeactivated };

            default:
                return null;
        }
    }

    private static InputEvent? ConvertButton(SDL_MouseButtonEvent e, InputKind kind, KeyModifiers modifiers, float density)
    {
        MouseButton? button = e.Button switch
        {
            SDLButton.SDL_BUTTON_LEFT => MouseButton.Left,
            SDLButton.SDL_BUTTON_MIDDLE => MouseButton.Middle,
            SDLButton.SDL_BUTTON_RIGHT => MouseButton.Right,
            SDLButton.SDL_BUTTON_X1 => MouseButton.Back,
            SDLButton.SDL_BUTTON_X2 => MouseButton.Forward,
            _ => null,
        };

        if (button == null)
        {
            return null;
        }

        return new InputEvent { Kind = kind, Position = ToPoint(e.x, e.y, density), Button = button.Value, Modifiers = modifiers };
    }

    private static InputEvent ConvertKey(SDL_KeyboardEvent e, InputKind kind, KeyModifiers modifiers) => new()
    {
        Kind = kind,
        Key = ToKey(e.key),
        IsOnNumberPad = e.scancode is >= SDL_Scancode.SDL_SCANCODE_KP_DIVIDE and <= SDL_Scancode.SDL_SCANCODE_KP_PERIOD,
        Modifiers = modifiers,
        IsRepeat = e.repeat,
    };

    private static Key ToKey(SDL_Keycode key) => key switch
    {
        SDL_Keycode.SDLK_TAB => Key.Tab,
        SDL_Keycode.SDLK_RETURN => Key.Enter,
        SDL_Keycode.SDLK_ESCAPE => Key.Escape,
        SDL_Keycode.SDLK_SPACE => Key.Space,
        SDL_Keycode.SDLK_BACKSPACE => Key.Backspace,
        SDL_Keycode.SDLK_INSERT => Key.Insert,
        SDL_Keycode.SDLK_DELETE => Key.Delete,
        SDL_Keycode.SDLK_LEFT => Key.Left,
        SDL_Keycode.SDLK_RIGHT => Key.Right,
        SDL_Keycode.SDLK_UP => Key.Up,
        SDL_Keycode.SDLK_DOWN => Key.Down,
        SDL_Keycode.SDLK_HOME => Key.Home,
        SDL_Keycode.SDLK_END => Key.End,
        SDL_Keycode.SDLK_PAGEUP => Key.PageUp,
        SDL_Keycode.SDLK_PAGEDOWN => Key.PageDown,
        SDL_Keycode.SDLK_APPLICATION => Key.Menu,
        SDL_Keycode.SDLK_AC_BACK => Key.Back,
        SDL_Keycode.SDLK_AC_FORWARD => Key.Forward,
        SDL_Keycode.SDLK_LSHIFT or SDL_Keycode.SDLK_RSHIFT => Key.Shift,
        SDL_Keycode.SDLK_LCTRL or SDL_Keycode.SDLK_RCTRL => Key.Ctrl,
        SDL_Keycode.SDLK_LALT or SDL_Keycode.SDLK_RALT => Key.Alt,
        SDL_Keycode.SDLK_PLUS or SDL_Keycode.SDLK_EQUALS => Key.Plus,
        SDL_Keycode.SDLK_MINUS => Key.Minus,
        >= SDL_Keycode.SDLK_0 and <= SDL_Keycode.SDLK_9 => Key.D0 + (int)(key - SDL_Keycode.SDLK_0),
        >= SDL_Keycode.SDLK_A and <= SDL_Keycode.SDLK_Z => Key.A + (int)(key - SDL_Keycode.SDLK_A),
        >= SDL_Keycode.SDLK_F1 and <= SDL_Keycode.SDLK_F12 => Key.F1 + (int)(key - SDL_Keycode.SDLK_F1),
        _ => Key.Other,
    };

    /// <summary>Converts the held modifier keys. AltGr counts as Ctrl and Alt, as in Windows.</summary>
    private static KeyModifiers ToModifiers(SDL_Keymod held, bool hasAltGr)
    {
        var modifiers = KeyModifiers.None;

        if ((held & SDL_Keymod.SDL_KMOD_SHIFT) != 0)
        {
            modifiers |= KeyModifiers.Shift;
        }

        var isAltGrHeld = hasAltGr && (held & SDL_Keymod.SDL_KMOD_RALT) != 0;

        if ((held & SDL_Keymod.SDL_KMOD_CTRL) != 0 || isAltGrHeld)
        {
            modifiers |= KeyModifiers.Ctrl;
        }

        if ((held & SDL_Keymod.SDL_KMOD_ALT) != 0)
        {
            modifiers |= KeyModifiers.Alt;
        }

        return modifiers;
    }

    private static InputEvent ConvertComposition(SDL_TextEditingEvent e)
    {
        var text = e.GetText() ?? string.Empty;

        // SDL counts code points. Both numbers are -1 when the input method doesn't say.
        var start = GetUtf16Length(text, e.start);
        var end = start + GetUtf16Length(text.AsSpan(start), e.length);

        return new InputEvent { Kind = InputKind.TextComposed, Text = text, ComposedRange = start..end };
    }

    /// <summary>Gets the length of the first code points of a text in UTF-16 units.</summary>
    private static int GetUtf16Length(ReadOnlySpan<char> text, int codePoints)
    {
        var length = 0;

        foreach (var rune in text.EnumerateRunes())
        {
            if (codePoints <= 0)
            {
                break;
            }

            length += rune.Utf16SequenceLength;
            codePoints--;
        }

        return length;
    }

    /// <summary>Gets the pixel that contains a position in units of SDL, which is negative beside the window during a drag.</summary>
    private static Point ToPoint(float x, float y, float density) => new((int)MathF.Floor(x * density), (int)MathF.Floor(y * density));
}
