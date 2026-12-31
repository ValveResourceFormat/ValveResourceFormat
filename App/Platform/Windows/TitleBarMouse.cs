using System.Drawing;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using ValveResourceFormat.UI.Core;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace ValveResourceFormat.App.Platform;

/// <summary>
/// Handles the mouse on the title bar, for which Windows sends messages of the window frame.
/// Queues input for the content, and clicks the three buttons of the system. Main thread only.
/// </summary>
[SupportedOSPlatform("windows10.0.19041")]
internal static class TitleBarMouse
{
    /// <summary>Hit test result of the button that is held, or 0.</summary>
    private static uint HeldButton;

    /// <summary><c>GetMessageTime</c> of the last press on a button or the content, or null after one on the free part.</summary>
    private static int? PressTime;

    /// <summary>Handles a message before SDL.</summary>
    /// <returns>Whether SDL and Windows must not get the message.</returns>
    public static bool Handle(HWND hwnd, PlatformWindow window, uint msg, WPARAM wParam, LPARAM lParam)
    {
        // Let a double click on the free part maximize, also when the first press closes a menu
        if (msg == PInvoke.WM_NCLBUTTONDOWN && wParam == PInvoke.HTCAPTION)
        {
            PressTime = null;
        }

        if (msg is PInvoke.WM_NCLBUTTONDOWN or PInvoke.WM_NCLBUTTONDBLCLK or PInvoke.WM_NCRBUTTONDOWN or PInvoke.WM_NCMBUTTONDOWN)
        {
            // Read before the UI thread closes the menu
            var hasMenu = window.IsMenuOpen;
            CloseMenus(window);

            if (hasMenu)
            {
                // A press that closes a menu does nothing else
                return true;
            }
        }

        switch (msg)
        {
            case PInvoke.WM_NCMOUSEMOVE:
                MoveTo(hwnd, window, (uint)wParam.Value, ToContent(hwnd, lParam));
                return false;

            // Also sent when a press captures the mouse
            case PInvoke.WM_NCMOUSELEAVE when HeldButton == 0:
                MoveTo(hwnd, window, null, FindInContent(hwnd));
                return false;

            // Can arrive before the first move on the title bar
            case PInvoke.WM_MOUSELEAVE:
                OnWindowChanged(hwnd, window);
                return false;

            case PInvoke.WM_NCLBUTTONDOWN when IsButton((uint)wParam.Value):
            case PInvoke.WM_NCLBUTTONDBLCLK when IsButton((uint)wParam.Value):
                Press(hwnd, window, (uint)wParam.Value, ToContent(hwnd, lParam));
                return true;

            // Ignore the second of two quick clicks, when the first one hit a button or closed a tab
            case PInvoke.WM_NCLBUTTONDBLCLK when wParam == PInvoke.HTCAPTION && IsSoonAfterPress():
                return true;

            case PInvoke.WM_LBUTTONDOWN:
                PressTime = PInvoke.GetMessageTime();
                return false;

            case PInvoke.WM_MOUSEMOVE when HeldButton != 0:
                var position = MainWindowProcedure.ToPoint(lParam);
                MoveTo(hwnd, window, MainWindowProcedure.HitTest(hwnd, position), position);
                return true;

            case PInvoke.WM_MOUSEMOVE:
                MoveTo(hwnd, window, null, MainWindowProcedure.ToPoint(lParam));
                return false;

            case PInvoke.WM_LBUTTONUP when HeldButton != 0:
                Release(hwnd, window, MainWindowProcedure.ToPoint(lParam));
                return true;

            // SDL would also report a press of the held left button, at the last position in the content
            case PInvoke.WM_RBUTTONDOWN or PInvoke.WM_RBUTTONUP when HeldButton != 0:
            case PInvoke.WM_MBUTTONDOWN or PInvoke.WM_MBUTTONUP when HeldButton != 0:
            case PInvoke.WM_XBUTTONDOWN or PInvoke.WM_XBUTTONUP when HeldButton != 0:
                return true;

            case PInvoke.WM_CAPTURECHANGED when HeldButton != 0:
                HeldButton = 0;
                window.AddInput(new InputEvent { Kind = InputKind.ButtonReleased, Button = MouseButton.Left, Position = PlatformWindow.Outside });
                return false;

            default:
                return false;
        }
    }

    /// <summary>Closes the open menu and leaves the menu bar, with a click outside of all controls.</summary>
    public static void CloseMenus(PlatformWindow window)
    {
        if (window.IsMenuActive)
        {
            window.AddInput(new InputEvent { Kind = InputKind.ButtonPressed, Button = MouseButton.Left, Position = PlatformWindow.Outside });
            window.AddInput(new InputEvent { Kind = InputKind.ButtonReleased, Button = MouseButton.Left, Position = PlatformWindow.Outside });
        }
    }

    /// <summary>Sends the new position of the pointer before the first frame of a new size. The old position could highlight another button.</summary>
    public static void OnResizing(HWND hwnd, PlatformWindow window)
    {
        if (window.IsPointerOnTitleBar && PInvoke.GetCursorPos(out var position))
        {
            PInvoke.ScreenToClient(hwnd, ref position);
            window.AddInput(new InputEvent { Kind = InputKind.PointerMoved, Position = position });
        }
    }

    /// <summary>Checks what is under the pointer after the window has changed, because a resting pointer sends no message.</summary>
    public static void OnWindowChanged(HWND hwnd, PlatformWindow window)
    {
        if (HeldButton == 0 && PInvoke.GetCapture() == hwnd)
        {
            // A control of the content is held, such as a dragged tab, and gets all moves
            return;
        }

        if (TryFindPointer(hwnd, out var position))
        {
            MoveTo(hwnd, window, MainWindowProcedure.HitTest(hwnd, position), position);
        }
        else
        {
            MoveTo(hwnd, window, null, PlatformWindow.Outside);
        }
    }

    /// <summary>Gets the position of the pointer in pixels of the content, unless another window is there.</summary>
    private static bool TryFindPointer(HWND hwnd, out Point position)
    {
        if (!PInvoke.GetCursorPos(out position) || PInvoke.WindowFromPoint(position) != hwnd)
        {
            return false;
        }

        PInvoke.ScreenToClient(hwnd, ref position);
        return true;
    }

    /// <summary>Gets the position of the pointer, or <see cref="PlatformWindow.Outside"/> on the frame and beside the window.</summary>
    private static Point FindInContent(HWND hwnd)
    {
        if (TryFindPointer(hwnd, out var position) && MainWindowProcedure.HitTest(hwnd, position) == null)
        {
            return position;
        }

        return PlatformWindow.Outside;
    }

    /// <summary>Whether a hit test result is a button of the system.</summary>
    private static bool IsButton(uint? hit) => hit is PInvoke.HTMINBUTTON or PInvoke.HTMAXBUTTON or PInvoke.HTCLOSE;

    /// <summary>Converts the screen position of a message for the frame to pixels of the content.</summary>
    private static Point ToContent(HWND hwnd, LPARAM lParam)
    {
        var position = MainWindowProcedure.ToPoint(lParam);
        PInvoke.ScreenToClient(hwnd, ref position);
        return position;
    }

    private static bool IsSoonAfterPress()
    {
        if (PressTime == null)
        {
            return false;
        }

        var elapsed = unchecked((uint)(PInvoke.GetMessageTime() - PressTime.Value));
        return elapsed <= PInvoke.GetDoubleClickTime();
    }

    /// <summary>Moves the pointer onto the title bar, or away from there. SDL reports all other moves.</summary>
    /// <param name="hwnd">Handle of the window.</param>
    /// <param name="window">Main window.</param>
    /// <param name="hit">Hit test result at the position, or null for the content.</param>
    /// <param name="position">Position in pixels of the content.</param>
    private static void MoveTo(HWND hwnd, PlatformWindow window, uint? hit, Point position)
    {
        var wasOnTitleBar = window.IsPointerOnTitleBar;
        window.IsPointerOnTitleBar = IsButton(hit) || hit == PInvoke.HTCAPTION;

        if (window.IsPointerOnTitleBar)
        {
            window.AddInput(new InputEvent { Kind = InputKind.PointerMoved, Position = position });
            TrackLeaving(hwnd);
        }
        else if (wasOnTitleBar)
        {
            // An edge that resizes the window can lie over a button
            var newPosition = hit == null ? position : PlatformWindow.Outside;
            window.AddInput(new InputEvent { Kind = InputKind.PointerMoved, Position = newPosition });
        }
    }

    /// <summary>Requests one <c>WM_NCMOUSELEAVE</c> for when the pointer leaves the frame of the window.</summary>
    private static void TrackLeaving(HWND hwnd)
    {
        var request = new TRACKMOUSEEVENT
        {
            cbSize = (uint)Marshal.SizeOf<TRACKMOUSEEVENT>(),
            dwFlags = TRACKMOUSEEVENT_FLAGS.TME_LEAVE | TRACKMOUSEEVENT_FLAGS.TME_NONCLIENT,
            hwndTrack = hwnd,
        };

        PInvoke.TrackMouseEvent(ref request);
    }

    private static void Press(HWND hwnd, PlatformWindow window, uint button, Point position)
    {
        HeldButton = button;
        PressTime = PInvoke.GetMessageTime();
        window.IsPointerOnTitleBar = true;

        // Get the release outside of the window too
        PInvoke.SetCapture(hwnd);
        window.AddInput(new InputEvent { Kind = InputKind.ButtonPressed, Button = MouseButton.Left, Position = position });
    }

    private static void Release(HWND hwnd, PlatformWindow window, Point position)
    {
        var button = HeldButton;
        var hit = MainWindowProcedure.HitTest(hwnd, position);

        HeldButton = 0;
        PInvoke.ReleaseCapture();

        var releasedAt = IsButton(hit) ? position : PlatformWindow.Outside;
        window.AddInput(new InputEvent { Kind = InputKind.ButtonReleased, Button = MouseButton.Left, Position = releasedAt });
        MoveTo(hwnd, window, hit, position);

        if (hit == button)
        {
            MainWindowProcedure.ClickButton(hwnd, button);
        }
    }
}
