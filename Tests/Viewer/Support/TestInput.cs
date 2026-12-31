using System.Drawing;
using System.Text;
using SDL;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.UI.Core;

namespace Tests.Viewer
{
    /// <summary>Mouse and keyboard that send the events of SDL to a window.</summary>
    internal sealed class TestInput
    {
        /// <summary>Scan code of a real key. SDL leaves the code out when SDL itself releases a key.</summary>
        private const ushort ScanCode = 1;

        private readonly PlatformWindow Window;

        private Point Pointer;

        /// <summary>Mouse buttons that are held.</summary>
        private SDL_MouseButtonFlags Buttons;

        /// <summary>Time of the next events.</summary>
        public TimeSpan Time { get; set; }

        /// <summary>Modifier keys that are held for the mouse.</summary>
        public SDL_Keymod Held { get; set; }

        /// <summary>Text of the clipboard.</summary>
        public string ClipboardText { get; set; } = string.Empty;

        // Not created for each event, because tests count allocations
        private readonly Func<string> ReadClipboard;

        public TestInput(PlatformWindow window)
        {
            Window = window;
            ReadClipboard = () => ClipboardText;
        }

        /// <summary>Sends an event the way the main thread does.</summary>
        public void Send(SDL_Event e)
        {
            e.common.timestamp = (ulong)Time.TotalNanoseconds;
            SdlInput.Send(e, Held, Window, ReadClipboard);
        }

        public void Send(SDL_EventType type) => Send(new SDL_Event { type = (uint)type });

        public void MoveTo(Point point)
        {
            var distance = point - new Size(Pointer);
            Pointer = point;

            var e = new SDL_Event { type = (uint)SDL_EventType.SDL_EVENT_MOUSE_MOTION };
            e.motion.x = point.X + 0.5f;
            e.motion.y = point.Y + 0.5f;
            e.motion.xrel = distance.X;
            e.motion.yrel = distance.Y;
            e.motion.state = Buttons;
            Send(e);
        }

        /// <summary>Moves the pointer to the middle of a control in the last frame.</summary>
        public void MoveTo(Control control) => MoveTo(control.Place.Location + control.Place.Size / 2);

        public void Press(SDLButton button = SDLButton.SDL_BUTTON_LEFT)
        {
            Buttons |= SDL3.SDL_BUTTON(button);
            SendButton(SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN, button);
        }

        public void Release(SDLButton button = SDLButton.SDL_BUTTON_LEFT)
        {
            Buttons &= ~SDL3.SDL_BUTTON(button);
            SendButton(SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP, button);
        }

        public void Click(Point point, SDLButton button = SDLButton.SDL_BUTTON_LEFT)
        {
            MoveTo(point);
            Press(button);
            Release(button);
        }

        /// <summary>Clicks the middle of a control in the last frame.</summary>
        public void Click(Control control, SDLButton button = SDLButton.SDL_BUTTON_LEFT)
        {
            MoveTo(control);
            Press(button);
            Release(button);
        }

        private void SendButton(SDL_EventType type, SDLButton button)
        {
            var e = new SDL_Event { type = (uint)type };
            e.button.button = (byte)button;
            e.button.x = Pointer.X + 0.5f;
            e.button.y = Pointer.Y + 0.5f;
            Send(e);
        }

        /// <summary>Turns the wheel by notches, positive away from the user.</summary>
        public void TurnWheel(float notches)
        {
            var e = new SDL_Event { type = (uint)SDL_EventType.SDL_EVENT_MOUSE_WHEEL };
            e.wheel.y = notches;
            Send(e);
        }

        /// <summary>Presses the key of each character, and sends the text that the system makes of that key.</summary>
        public void TypeText(string text)
        {
            foreach (var character in text)
            {
                // The codes of these keys are the characters
                PressKey((SDL_Keycode)char.ToLowerInvariant(character));
                SendText(character.ToString());
            }
        }

        /// <summary>Types a plus or minus on the number pad.</summary>
        public void TypeNumberPadSign(char sign)
        {
            var e = new SDL_Event { type = (uint)SDL_EventType.SDL_EVENT_KEY_DOWN };
            e.key.key = (SDL_Keycode)sign;
            e.key.scancode = sign == '+' ? SDL_Scancode.SDL_SCANCODE_KP_PLUS : SDL_Scancode.SDL_SCANCODE_KP_MINUS;
            e.key.raw = ScanCode;
            Send(e);
            SendText(sign.ToString());
        }

        public unsafe void SendText(string text)
        {
            fixed (byte* bytes = GetTerminatedBytes(text))
            {
                var e = new SDL_Event { type = (uint)SDL_EventType.SDL_EVENT_TEXT_INPUT };
                e.text.text = bytes;
                Send(e);
            }
        }

        /// <summary>Changes the incomplete text of an input method.</summary>
        public unsafe void Compose(string text, int start = -1, int length = -1)
        {
            fixed (byte* bytes = GetTerminatedBytes(text))
            {
                var e = new SDL_Event { type = (uint)SDL_EventType.SDL_EVENT_TEXT_EDITING };
                e.edit.text = bytes;
                e.edit.start = start;
                e.edit.length = length;
                Send(e);
            }
        }

        private static byte[] GetTerminatedBytes(string text) => Encoding.UTF8.GetBytes(text + '\0');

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
