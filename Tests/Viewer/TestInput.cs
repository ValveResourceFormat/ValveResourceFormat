using System.Drawing;
using SDL;
using Source2Viewer.Platform;
using Source2Viewer.UI.Core;

namespace Tests.Viewer
{
    /// <summary>Mouse and keyboard that send the events of SDL to a window.</summary>
    internal sealed class TestInput(PlatformWindow window)
    {
        /// <summary>Scan code of a real key. SDL leaves the code out when SDL itself releases a key.</summary>
        private const ushort ScanCode = 1;

        private Point Pointer;

        /// <summary>Sends an event the way the main thread does.</summary>
        public void Send(SDL_Event e)
        {
            if (SdlInput.Convert(e) is { } input)
            {
                window.AddInput(input);
            }
        }

        public void Send(SDL_EventType type) => Send(new SDL_Event { type = (uint)type });

        public void MoveTo(Point point)
        {
            Pointer = point;

            var e = new SDL_Event { type = (uint)SDL_EventType.SDL_EVENT_MOUSE_MOTION };
            e.motion.x = point.X + 0.5f;
            e.motion.y = point.Y + 0.5f;
            Send(e);
        }

        /// <summary>Moves the pointer to the middle of a control in the last frame.</summary>
        public void MoveTo(Control control) => MoveTo(control.Place.Location + control.Place.Size / 2);

        public void Press(SDLButton button = SDLButton.SDL_BUTTON_LEFT) => SendButton(SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN, button);

        public void Release(SDLButton button = SDLButton.SDL_BUTTON_LEFT) => SendButton(SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP, button);

        public void Click(Control control)
        {
            MoveTo(control);
            Press();
            Release();
        }

        private void SendButton(SDL_EventType type, SDLButton button)
        {
            var e = new SDL_Event { type = (uint)type };
            e.button.button = (byte)button;
            e.button.x = Pointer.X + 0.5f;
            e.button.y = Pointer.Y + 0.5f;
            Send(e);
        }

        public void PressKey(SDL_Keycode key, SDL_Keymod modifiers = SDL_Keymod.SDL_KMOD_NONE, bool isRepeat = false)
            => SendKey(SDL_EventType.SDL_EVENT_KEY_DOWN, key, modifiers, isRepeat, ScanCode);

        public void ReleaseKey(SDL_Keycode key) => SendKey(SDL_EventType.SDL_EVENT_KEY_UP, key, SDL_Keymod.SDL_KMOD_NONE, isRepeat: false, ScanCode);

        /// <summary>Presses and releases a key.</summary>
        public void Type(SDL_Keycode key, SDL_Keymod modifiers = SDL_Keymod.SDL_KMOD_NONE)
        {
            PressKey(key, modifiers);
            ReleaseKey(key);
        }

        /// <summary>Activates another window, before which SDL releases the held key.</summary>
        public void DeactivateWindow(SDL_Keycode heldKey)
        {
            SendKey(SDL_EventType.SDL_EVENT_KEY_UP, heldKey, SDL_Keymod.SDL_KMOD_NONE, isRepeat: false, scanCode: 0);
            Send(SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST);
        }

        private void SendKey(SDL_EventType type, SDL_Keycode key, SDL_Keymod modifiers, bool isRepeat, ushort scanCode)
        {
            var e = new SDL_Event { type = (uint)type };
            e.key.key = key;
            e.key.mod = modifiers;
            e.key.repeat = isRepeat;
            e.key.raw = scanCode;
            Send(e);
        }
    }
}
