using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Source2Viewer.UI.Base;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Source2Viewer.Platform;

/// <summary>
/// Window procedure of the main window, in front of that of SDL. It gives the place of the title bar to the content,
/// tells Windows which part of the bar is under the pointer, and holds Windows until the screen shows a new size.
/// </summary>
[SupportedOSPlatform("windows10.0.19041")]
internal static unsafe class MainWindowProcedure
{
    /// <summary>Free pixels beside a maximized window, where the pointer brings back a taskbar that hides itself.</summary>
    private const int HiddenTaskbarGap = 2;

    // Windows calls a static method, and there is only one main window per process
    private static PlatformWindow? Window;

    /// <summary>Smallest size of the window at 100% scale, frame included.</summary>
    private static Size MinimumSize;

    /// <summary>Takes over the frame of the window, from its next size on.</summary>
    /// <param name="window">The main window.</param>
    /// <param name="hwnd">Handle of the main window.</param>
    /// <param name="minimumSize">Smallest size of the window at 100% scale, frame included.</param>
    public static void Attach(PlatformWindow window, HWND hwnd, Size minimumSize)
    {
        Window = window;
        MinimumSize = minimumSize;

        if (!PInvoke.SetWindowSubclass(hwnd, &WndProc, 0, 0))
        {
            throw new InvalidOperationException("Failed to put a window procedure in front of SDL");
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT WndProc(HWND hwnd, uint msg, WPARAM wParam, LPARAM lParam, nuint id, nuint data)
    {
        // An exception ends the process, as it does on any other thread
        try
        {
            return OnMessage(hwnd, msg, wParam, lParam);
        }
        catch (Exception e) when (SdlPlatform.IsBoxOnMainThread)
        {
            // The exception would take away the box of the error before
            Log.Error(nameof(MainWindowProcedure), $"Failed to handle window message {msg} while an error box is open: {e}");
            return default;
        }
    }

    private static LRESULT OnMessage(HWND hwnd, uint msg, WPARAM wParam, LPARAM lParam)
    {
        switch (msg)
        {
            case PInvoke.WM_NCCALCSIZE when wParam == 1:
                RemoveFrame(hwnd, ref ((NCCALCSIZE_PARAMS*)lParam.Value)->rgrc._0);
                return default;

            case PInvoke.WM_NCHITTEST:
                var point = ToPoint(lParam);
                PInvoke.ScreenToClient(hwnd, ref point);
                PInvoke.GetClientRect(hwnd, out var client);

                if (HitTest(Window!.TitleBar, point, client.Width, PInvoke.IsZoomed(hwnd), PInvoke.GetDpiForWindow(hwnd)) is { } hit)
                {
                    return new LRESULT((nint)hit);
                }

                break;

            case PInvoke.WM_NCLBUTTONDOWN when IsButton(wParam):
                // Windows would draw a button of its own
                return default;

            case PInvoke.WM_NCLBUTTONUP when IsButton(wParam):
                OnButtonReleased(hwnd, (uint)wParam.Value);
                return default;

            case PInvoke.WM_NCRBUTTONUP when wParam == PInvoke.HTCAPTION:
                OpenSystemMenu(hwnd, ToPoint(lParam));
                return default;

            // SDL ignores Alt+Space, which opens the system menu
            case PInvoke.WM_SYSCOMMAND when (wParam & 0xFFF0) == PInvoke.SC_KEYMENU && lParam == ' ':
                return PInvoke.DefWindowProc(hwnd, msg, wParam, lParam);

            // SDL closes only when it saw the press of Alt, which an open menu takes
            case PInvoke.WM_SYSKEYDOWN when wParam == (nuint)VIRTUAL_KEY.VK_F4:
                return PInvoke.DefWindowProc(hwnd, msg, wParam, lParam);

            // SDL adds the height of a title bar that the window doesn't have
            case PInvoke.WM_GETDPISCALEDSIZE:
                return PInvoke.DefWindowProc(hwnd, msg, wParam, lParam);

            // RunLoop closes the app, and stands still while a menu is open or the window is dragged
            case PInvoke.WM_CLOSE:
            case PInvoke.WM_SHOWWINDOW when wParam == 0:
                PInvoke.SendMessage(hwnd, PInvoke.WM_CANCELMODE, 0, 0);
                break;
        }

        var result = PInvoke.DefSubclassProc(hwnd, msg, wParam, lParam);

        switch (msg)
        {
            case PInvoke.WM_GETMINMAXINFO:
                var minimum = WindowsPlatform.Scale(MinimumSize, hwnd);
                ((MINMAXINFO*)lParam.Value)->ptMinTrackSize = new Point(minimum);
                break;

            // RunLoop would get the event of SDL only after a drag. SDL has validated the window by now. After an
            // exception before that, Windows would repeat the message without end, and no error box could show
            case PInvoke.WM_PAINT:
                Window!.FrameNeeded?.Invoke();
                break;

            // SDL knows the display and its mode by now, but RunLoop would get its events only after a drag
            case PInvoke.WM_DISPLAYCHANGE:
                SdlPlatform.UpdateRefreshInterval(Window!);
                break;

            case PInvoke.WM_WINDOWPOSCHANGED:
                SdlPlatform.UpdateRefreshInterval(Window!);
                OnWindowPosChanged(hwnd, ((WINDOWPOS*)lParam.Value)->flags);
                break;
        }

        return result;
    }

    /// <summary>Position on the screen in a mouse message. It is negative left of the primary monitor and above it.</summary>
    private static Point ToPoint(LPARAM lParam) => new(unchecked((int)lParam.Value));

    /// <summary>Shrinks the bounds of the window to its content, which starts at the top edge.</summary>
    /// <param name="hwnd">Handle of the window, which already has its new state and scale.</param>
    /// <param name="area">The bounds of the window on the screen, and then those of its content.</param>
    private static void RemoveFrame(HWND hwnd, ref RECT area)
    {
        var dpi = PInvoke.GetDpiForWindow(hwnd);
        var frameX = PInvoke.GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CXFRAME, dpi);
        var frameY = PInvoke.GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CYFRAME, dpi);

        area.left += frameX;
        area.right -= frameX;
        area.bottom -= frameY;

        if (PInvoke.IsZoomed(hwnd))
        {
            // Windows places a maximized window with its frame and padding outside of the screen
            var padding = PInvoke.GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CXPADDEDBORDER, dpi);

            area.left += padding;
            area.top += frameY + padding;
            area.right -= padding;
            area.bottom -= padding;

            LeaveGapForHiddenTaskbars(ref area);
        }
    }

    private static void LeaveGapForHiddenTaskbars(ref RECT area)
    {
        var monitor = PInvoke.MonitorFromRect(in area, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);
        var bounds = WindowsPlatform.GetMonitorInfo(monitor).rcMonitor;

        if (HasHiddenTaskbar(bounds, PInvoke.ABE_LEFT))
        {
            area.left += HiddenTaskbarGap;
        }

        if (HasHiddenTaskbar(bounds, PInvoke.ABE_TOP))
        {
            area.top += HiddenTaskbarGap;
        }

        if (HasHiddenTaskbar(bounds, PInvoke.ABE_RIGHT))
        {
            area.right -= HiddenTaskbarGap;
        }

        if (HasHiddenTaskbar(bounds, PInvoke.ABE_BOTTOM))
        {
            area.bottom -= HiddenTaskbarGap;
        }
    }

    /// <summary>Whether a taskbar hides itself at this edge of the monitor with these bounds.</summary>
    private static bool HasHiddenTaskbar(RECT monitorBounds, uint edge)
    {
        var data = new APPBARDATA
        {
            cbSize = (uint)sizeof(APPBARDATA),
            uEdge = edge,
            rc = monitorBounds,
        };

        return PInvoke.SHAppBarMessage(PInvoke.ABM_GETAUTOHIDEBAREX, ref data) != 0;
    }

    /// <summary>Finds what the title bar has at a point.</summary>
    /// <param name="titleBar">Title bar of the last frame that was presented.</param>
    /// <param name="point">The point in pixels of the content, negative over the frame.</param>
    /// <param name="width">Width of the content in pixels.</param>
    /// <param name="isMaximized">Whether the window is maximized. It has no edges that resize then, so the first row of pixels moves it too.</param>
    /// <param name="dpi">Scale of the window in DPI.</param>
    /// <returns>The answer to <c>WM_NCHITTEST</c>, or null below the title bar.</returns>
    internal static uint? HitTest(TitleBar titleBar, Point point, int width, bool isMaximized, uint dpi)
    {
        if (point.Y >= titleBar.Height)
        {
            return null;
        }

        if (!isMaximized)
        {
            var frame = PInvoke.GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CXFRAME, dpi);
            var padding = PInvoke.GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CXPADDEDBORDER, dpi);

            if (point.Y <= padding)
            {
                if (point.X <= frame)
                {
                    return PInvoke.HTTOPLEFT;
                }

                return point.X >= width - frame ? PInvoke.HTTOPRIGHT : PInvoke.HTTOP;
            }

            var edge = frame + padding;

            if (point.X <= edge)
            {
                return PInvoke.HTLEFT;
            }

            if (point.X >= width - edge)
            {
                return PInvoke.HTRIGHT;
            }
        }

        if (titleBar.Close.Contains(point))
        {
            return PInvoke.HTCLOSE;
        }

        if (titleBar.Maximize.Contains(point))
        {
            return PInvoke.HTMAXBUTTON;
        }

        return titleBar.Minimize.Contains(point) ? PInvoke.HTMINBUTTON : PInvoke.HTCAPTION;
    }

    /// <summary>Whether a mouse message of the frame is about one of the three buttons.</summary>
    private static bool IsButton(WPARAM hit) => (uint)hit.Value is PInvoke.HTMINBUTTON or PInvoke.HTMAXBUTTON or PInvoke.HTCLOSE;

    private static void OnButtonReleased(HWND hwnd, uint button)
    {
        switch (button)
        {
            case PInvoke.HTMINBUTTON:
                PInvoke.ShowWindow(hwnd, SHOW_WINDOW_CMD.SW_MINIMIZE);
                break;

            case PInvoke.HTMAXBUTTON:
                PInvoke.ShowWindow(hwnd, PInvoke.IsZoomed(hwnd) ? SHOW_WINDOW_CMD.SW_NORMAL : SHOW_WINDOW_CMD.SW_MAXIMIZE);
                break;

            case PInvoke.HTCLOSE:
                PInvoke.PostMessage(hwnd, PInvoke.WM_CLOSE, 0, 0);
                break;
        }
    }

    /// <summary>Shows the system menu of the window at a point on the screen, and runs the chosen item.</summary>
    private static void OpenSystemMenu(HWND hwnd, Point point)
    {
        var menu = PInvoke.GetSystemMenu(hwnd, false);
        var isMaximized = PInvoke.IsZoomed(hwnd);

        // Windows does this only when it opens the menu itself
        SetEnabled(menu, PInvoke.SC_RESTORE, isMaximized);
        SetEnabled(menu, PInvoke.SC_MOVE, true);
        SetEnabled(menu, PInvoke.SC_SIZE, !isMaximized);
        SetEnabled(menu, PInvoke.SC_MAXIMIZE, !isMaximized);

        var command = PInvoke.TrackPopupMenu(menu, TRACK_POPUP_MENU_FLAGS.TPM_RETURNCMD, point.X, point.Y, 0, hwnd);

        if (command != 0)
        {
            PInvoke.SendMessage(hwnd, PInvoke.WM_SYSCOMMAND, (WPARAM)(uint)command.Value, 0);
        }
    }

    private static void SetEnabled(HMENU menu, uint command, bool isEnabled)
        => PInvoke.EnableMenuItem(menu, command, isEnabled ? MENU_ITEM_FLAGS.MF_ENABLED : MENU_ITEM_FLAGS.MF_GRAYED);

    /// <summary>Holds Windows until the screen shows a frame of the new size, or the first one after the window was hidden or minimized.</summary>
    private static void OnWindowPosChanged(HWND hwnd, SET_WINDOW_POS_FLAGS flags)
    {
        var window = Window!;
        var wasMinimized = window.IsMinimized;
        window.IsMinimized = PInvoke.IsIconic(hwnd);

        if (window.IsMinimized)
        {
            return;
        }

        PInvoke.GetClientRect(hwnd, out var client);
        var size = new Size(client.Width, client.Height);
        var scale = PInvoke.GetDpiForWindow(hwnd) / 96f;
        var isShown = wasMinimized || flags.HasFlag(SET_WINDOW_POS_FLAGS.SWP_SHOWWINDOW);

        if (size == window.Size && scale == window.Scale && !isShown)
        {
            return;
        }

        window.RequestFrame(size, scale);

        if (PInvoke.IsWindowVisible(hwnd))
        {
            WindowsPlatform.WaitForFrame(window);

            // Windows would move the window on before the compositor shows the frame
            PInvoke.DwmFlush();
        }
    }
}
