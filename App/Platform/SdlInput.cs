using System.Drawing;
using SDL;
using Source2Viewer.UI.Core;

namespace Source2Viewer.Platform;

/// <summary>Converts SDL events to the input of a window.</summary>
internal static class SdlInput
{
    /// <summary>Converts an event, or returns null for an event that no window handles.</summary>
    public static InputEvent? Convert(in SDL_Event e)
    {
        switch (e.Type)
        {
            case SDL_EventType.SDL_EVENT_MOUSE_MOTION:
                return new InputEvent { Kind = InputKind.PointerMoved, Position = ToPoint(e.motion.x, e.motion.y) };

            case SDL_EventType.SDL_EVENT_WINDOW_MOUSE_LEAVE:
                return new InputEvent { Kind = InputKind.PointerLeft };

            case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN:
                return ConvertButton(e.button, InputKind.ButtonPressed);

            case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP:
                return ConvertButton(e.button, InputKind.ButtonReleased);

            case SDL_EventType.SDL_EVENT_KEY_DOWN:
                return ConvertKey(e.key, InputKind.KeyPressed);

            // SDL releases held keys before the window loses the focus, without a scan code.
            // Ignore such a release, or Space would press a button.
            case SDL_EventType.SDL_EVENT_KEY_UP when e.key.raw != 0:
                return ConvertKey(e.key, InputKind.KeyReleased);

            case SDL_EventType.SDL_EVENT_WINDOW_FOCUS_GAINED:
                return new InputEvent { Kind = InputKind.WindowActivated };

            case SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST:
                return new InputEvent { Kind = InputKind.WindowDeactivated };

            default:
                return null;
        }
    }

    private static InputEvent? ConvertButton(SDL_MouseButtonEvent e, InputKind kind)
    {
        MouseButton? button = e.Button switch
        {
            SDLButton.SDL_BUTTON_LEFT => MouseButton.Left,
            SDLButton.SDL_BUTTON_MIDDLE => MouseButton.Middle,
            SDLButton.SDL_BUTTON_RIGHT => MouseButton.Right,
            _ => null,
        };

        if (button == null)
        {
            return null;
        }

        return new InputEvent { Kind = kind, Position = ToPoint(e.x, e.y), Button = button.Value };
    }

    private static InputEvent? ConvertKey(SDL_KeyboardEvent e, InputKind kind)
    {
        Key? key = e.key switch
        {
            SDL_Keycode.SDLK_TAB => Key.Tab,
            SDL_Keycode.SDLK_RETURN or SDL_Keycode.SDLK_KP_ENTER => Key.Enter,
            SDL_Keycode.SDLK_SPACE => Key.Space,
            _ => null,
        };

        if (key == null)
        {
            return null;
        }

        return new InputEvent { Kind = kind, Key = key.Value, Modifiers = ToModifiers(e.mod), IsRepeat = e.repeat };
    }

    private static KeyModifiers ToModifiers(SDL_Keymod held)
    {
        var modifiers = KeyModifiers.None;

        if ((held & SDL_Keymod.SDL_KMOD_SHIFT) != 0)
        {
            modifiers |= KeyModifiers.Shift;
        }

        if ((held & SDL_Keymod.SDL_KMOD_CTRL) != 0)
        {
            modifiers |= KeyModifiers.Ctrl;
        }

        if ((held & SDL_Keymod.SDL_KMOD_ALT) != 0)
        {
            modifiers |= KeyModifiers.Alt;
        }

        return modifiers;
    }

    /// <summary>Gets the pixel that contains a position, which is negative beside the window during a drag.</summary>
    private static Point ToPoint(float x, float y) => new((int)MathF.Floor(x), (int)MathF.Floor(y));
}
