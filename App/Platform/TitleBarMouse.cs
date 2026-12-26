using System.Drawing;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using ValveResourceFormat.UI.Core;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;

namespace ValveResourceFormat.App.Platform;

/// <summary>
/// Handles the mouse on the buttons in the title bar, for which Windows sends messages of the window frame.
/// Queues input for the content, and clicks the three buttons of the system. Main thread only.
/// </summary>
[SupportedOSPlatform("windows10.0.19041")]
internal static class TitleBarMouse
{
    /// <summary>Hit test result of the button that is held, or 0.</summary>
    private static uint HeldButton;

    /// <summary>Time of the last press on a button, from <c>GetMessageTime</c>.</summary>
    private static int PressTime;

    /// <summary>Handles a message before SDL.</summary>
    /// <returns>Whether SDL and Windows must not get the message.</returns>
    public static bool Handle(HWND hwnd, PlatformWindow window, uint msg, WPARAM wParam, LPARAM lParam)
    {
        switch (msg)
        {
            case PInvoke.WM_NCMOUSEMOVE:
                MoveTo(hwnd, window, (uint)wParam.Value, ToContent(hwnd, lParam));
                return false;

            // Also sent when a press captures the mouse
            case PInvoke.WM_NCMOUSELEAVE when HeldButton == 0:
                MoveTo(hwnd, window, null, PlatformWindow.Outside);
                return false;

            // Close the open menu with a press outside of all controls
            case PInvoke.WM_NCLBUTTONDOWN or PInvoke.WM_NCLBUTTONDBLCLK or PInvoke.WM_NCRBUTTONDOWN or PInvoke.WM_NCMBUTTONDOWN when !window.TitleBar.OpenMenu.IsEmpty:
                window.AddInput(new InputEvent { Kind = InputKind.ButtonPressed, Button = MouseButton.Left, Position = PlatformWindow.Outside });
                window.AddInput(new InputEvent { Kind = InputKind.ButtonReleased, Button = MouseButton.Left, Position = PlatformWindow.Outside });
                return true;

            case PInvoke.WM_NCLBUTTONDOWN when IsButton((uint)wParam.Value):
            case PInvoke.WM_NCLBUTTONDBLCLK when IsButton((uint)wParam.Value):
                Press(hwnd, window, (uint)wParam.Value, ToContent(hwnd, lParam));
                return true;

            // The first click was on a button, which has moved away with the new size of the window
            case PInvoke.WM_NCLBUTTONDBLCLK when wParam == PInvoke.HTCAPTION && IsSoonAfterPress():
                return true;

            case PInvoke.WM_MOUSEMOVE when HeldButton != 0:
                var position = MainWindowProcedure.ToPoint(lParam);
                MoveTo(hwnd, window, MainWindowProcedure.HitTest(hwnd, position), position);
                return true;

            case PInvoke.WM_MOUSEMOVE:
                MoveTo(hwnd, window, null, PlatformWindow.Outside);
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

    /// <summary>Sends the new position of the pointer before the first frame of a new size. The old position could highlight another button.</summary>
    public static void OnResizing(HWND hwnd, PlatformWindow window)
    {
        if (window.IsOnTitleBarButton && PInvoke.GetCursorPos(out var position))
        {
            PInvoke.ScreenToClient(hwnd, ref position);
            window.AddInput(new InputEvent { Kind = InputKind.PointerMoved, Position = position });
        }
    }

    /// <summary>Updates the button under the pointer after the window has changed, because a resting pointer sends no message.</summary>
    public static void OnWindowChanged(HWND hwnd, PlatformWindow window)
    {
        if (!PInvoke.GetCursorPos(out var position) || PInvoke.WindowFromPoint(position) != hwnd)
        {
            MoveTo(hwnd, window, null, PlatformWindow.Outside);
            return;
        }

        PInvoke.ScreenToClient(hwnd, ref position);
        MoveTo(hwnd, window, MainWindowProcedure.HitTest(hwnd, position), position);
    }

    /// <summary>Whether a hit test result is a button in the title bar. <c>HTOBJECT</c> is the button of the app.</summary>
    private static bool IsButton(uint? hit) => hit is PInvoke.HTOBJECT or PInvoke.HTMINBUTTON or PInvoke.HTMAXBUTTON or PInvoke.HTCLOSE;

    /// <summary>Converts the screen position of a message for the frame to pixels of the content.</summary>
    private static Point ToContent(HWND hwnd, LPARAM lParam)
    {
        var position = MainWindowProcedure.ToPoint(lParam);
        PInvoke.ScreenToClient(hwnd, ref position);
        return position;
    }

    private static bool IsSoonAfterPress() => unchecked((uint)(PInvoke.GetMessageTime() - PressTime)) <= PInvoke.GetDoubleClickTime();

    /// <summary>Moves the pointer in the content onto a button, or away from the last one.</summary>
    /// <param name="hwnd">Handle of the window.</param>
    /// <param name="window">Main window.</param>
    /// <param name="hit">Hit test result at the position. An edge that resizes the window can lie over a button.</param>
    /// <param name="position">Position in pixels of the content.</param>
    private static void MoveTo(HWND hwnd, PlatformWindow window, uint? hit, Point position)
    {
        var wasOnButton = window.IsOnTitleBarButton;
        window.IsOnTitleBarButton = IsButton(hit);

        if (window.IsOnTitleBarButton)
        {
            window.AddInput(new InputEvent { Kind = InputKind.PointerMoved, Position = position });
            TrackLeaving(hwnd);
        }
        else if (wasOnButton)
        {
            window.AddInput(new InputEvent { Kind = InputKind.PointerMoved, Position = PlatformWindow.Outside });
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
        window.IsOnTitleBarButton = true;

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
