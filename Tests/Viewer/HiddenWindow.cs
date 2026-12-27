using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.UI.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Tests.Viewer
{
    /// <summary>
    /// Hidden native window with <see cref="MainWindowProcedure"/> attached, and a mouse that sends window messages.
    /// Points of the mouse are in pixels of the content.
    /// </summary>
    [SupportedOSPlatform("windows10.0.19041")]
    internal sealed unsafe partial class HiddenWindow : IDisposable
    {
        private readonly HWND Handle;

        public PlatformWindow Window { get; }

        /// <summary>Place of the content on the screen.</summary>
        public Rectangle Content
        {
            get
            {
                var origin = Point.Empty;
                PInvoke.ScreenToClient(Handle, ref origin);
                PInvoke.GetClientRect(Handle, out var client);
                return new Rectangle(-origin.X, -origin.Y, client.Width, client.Height);
            }
        }

        /// <param name="bounds">Place of the window on the screen, frame included.</param>
        /// <param name="isMaximized">Whether the window is maximized.</param>
        /// <param name="window">Window that gets the size and the input, or null for a new one.</param>
        public HiddenWindow(Rectangle bounds, bool isMaximized, PlatformWindow? window = null)
        {
            var style = WINDOW_STYLE.WS_OVERLAPPEDWINDOW;

            if (isMaximized)
            {
                style |= WINDOW_STYLE.WS_MAXIMIZE;
            }

            fixed (char* className = "STATIC")
            {
                Handle = PInvoke.CreateWindowEx(0, className, null, style, bounds.X, bounds.Y, bounds.Width, bounds.Height, HWND.Null, HMENU.Null, HINSTANCE.Null, null);
            }

            if (Handle.IsNull)
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }

            Window = window ?? new PlatformWindow(1, 1);
            MainWindowProcedure.Attach(Window, Handle, smallestHeight: 0);
            UpdateFrame();
        }

        /// <summary>Makes Windows send <c>WM_NCCALCSIZE</c> again.</summary>
        public void UpdateFrame() => PInvoke.SetWindowPos(Handle, HWND.Null, 0, 0, 0, 0,
            SET_WINDOW_POS_FLAGS.SWP_FRAMECHANGED | SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE
            | SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);

        /// <summary>Presents a title bar with a smallest width, as the UI thread does.</summary>
        public void PresentTitleBar(int smallestWidth)
        {
            Window.OnPresented(Window.Size, new TitleBar { SmallestWidth = smallestWidth });
            MainWindowProcedure.OnTitleBarChanged(Handle);
        }

        /// <summary>Sends <c>WM_NCHITTEST</c> for a point on the screen.</summary>
        public nint HitTest(Point point) => PInvoke.SendMessage(Handle, PInvoke.WM_NCHITTEST, 0, Pack(point));

        /// <summary>Moves the pointer on the title bar or an edge.</summary>
        public void MoveOnFrame(Point point) => SendToFrame(PInvoke.WM_NCMOUSEMOVE, point);

        /// <summary>Moves the pointer in the content, or anywhere while a button is held.</summary>
        public void Move(Point point) => SendToContent(PInvoke.WM_MOUSEMOVE, point);

        /// <summary>Presses the left button on the title bar.</summary>
        public void Press(Point point) => SendToFrame(PInvoke.WM_NCLBUTTONDOWN, point);

        /// <summary>Releases the left button. The press has captured the mouse, so Windows gives the point in the content.</summary>
        public void Release(Point point) => SendToContent(PInvoke.WM_LBUTTONUP, point);

        /// <summary>Presses the left button on the title bar, and releases that button at another point.</summary>
        /// <returns>Whether that has requested to close the window.</returns>
        public bool ClosesByClick(Point press, Point release)
        {
            Press(press);
            Release(release);
            return PInvoke.PeekMessage(out _, Handle, PInvoke.WM_CLOSE, PInvoke.WM_CLOSE, PEEK_MESSAGE_REMOVE_TYPE.PM_REMOVE);
        }

        /// <summary>Sends a message with a position on the screen, as Windows does for the frame.</summary>
        private void SendToFrame(uint message, Point point)
        {
            var content = Content;
            var onScreen = new Point(content.X + point.X, content.Y + point.Y);
            PInvoke.SendMessage(Handle, message, (nuint)HitTest(onScreen), Pack(onScreen));
        }

        private void SendToContent(uint message, Point point) => PInvoke.SendMessage(Handle, message, 0, Pack(point));

        private static nint Pack(Point point) => (point.Y << 16) | (point.X & 0xFFFF);

        /// <summary>Whether the title bar keeps a message without a position from SDL.</summary>
        public bool IsKeptFromSdl(uint message, uint wParam = 0) => TitleBarMouse.Handle(Handle, Window, message, wParam, 0);

        /// <summary>Handles a posted message, so that the messages sent next have the current time.</summary>
        public void UpdateMessageTime()
        {
            PInvoke.PostMessage(Handle, PInvoke.WM_CLOSE, 0, 0);
            PInvoke.PeekMessage(out _, Handle, PInvoke.WM_CLOSE, PInvoke.WM_CLOSE, PEEK_MESSAGE_REMOVE_TYPE.PM_REMOVE);
        }

        /// <summary>Sends a message without parameters to the window.</summary>
        public void Send(uint message) => PInvoke.SendMessage(Handle, message, 0, 0);

        /// <summary>Presses the right Alt key.</summary>
        /// <param name="holdsCtrl">Whether Windows holds the left Ctrl key too, as for AltGr.</param>
        public void PressRightAlt(bool holdsCtrl)
        {
            var keys = new byte[256];

            if (holdsCtrl)
            {
                keys[(int)VIRTUAL_KEY.VK_LCONTROL] = 0x80;
            }

            // Changes only the keys that this thread sees
            SetKeyboardState(keys);
            PInvoke.SendMessage(Handle, PInvoke.WM_KEYDOWN, (nuint)VIRTUAL_KEY.VK_MENU, 0x1380001);
            SetKeyboardState(new byte[256]);
        }

        [LibraryImport("user32.dll")]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static partial bool SetKeyboardState(ReadOnlySpan<byte> keys);

        public void Dispose()
        {
            PInvoke.DestroyWindow(Handle);
            Window.Dispose();
        }
    }
}
