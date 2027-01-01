using System.Drawing;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.Shell;
using Windows.Win32.UI.WindowsAndMessaging;

namespace ValveResourceFormat.App.Platform;

/// <summary>
/// Window procedure of the main window, called before the one of SDL.
/// Extends the content over the title bar, and blocks a resize until the screen shows the new size.
/// </summary>
[SupportedOSPlatform("windows10.0.19041")]
internal static unsafe class MainWindowProcedure
{
    /// <summary>Gap in pixels beside a maximized window, where the pointer can reveal an auto-hidden taskbar.</summary>
    private const int HiddenTaskbarGap = 2;

    /// <summary>Command of the first item in <see cref="SystemMenuItems"/>.</summary>
    private const int FirstMenuItem = 0x1000;

    /// <summary>Distance between the commands of two items, because Windows uses the lowest four bits.</summary>
    private const int MenuItemStep = 0x10;

    /// <summary>Styles of the frame, which keep a window in fullscreen below the taskbar.</summary>
    public const WINDOW_STYLE FrameStyles = WINDOW_STYLE.WS_CAPTION | WINDOW_STYLE.WS_THICKFRAME | WINDOW_STYLE.WS_MAXIMIZEBOX | WINDOW_STYLE.WS_MAXIMIZE;

    // Windows calls a static method, and there is only one main window per process
    private static PlatformWindow? Window;

    /// <summary>Items of the app in the system menu.</summary>
    private static (string Text, Action Choose)[] SystemMenuItems = [];

    /// <summary>Smallest height of the window at 100% scale, frame included.</summary>
    private static int SmallestHeight;

    /// <summary>Callback that returns whether the session may end, after all questions to the user.</summary>
    private static Func<bool>? ConfirmSessionEnd;

    /// <summary>Callback that closes the app when the session ends, and returns once everything is closed.</summary>
    private static Action? EndSession;

    /// <summary>Callback before the user moves or resizes the window, or uses the system menu.</summary>
    private static Action? ModalLoopBegins;

    /// <summary>Takes over the frame of the main window, starting with the next size change.</summary>
    /// <param name="window">Main window.</param>
    /// <param name="hwnd">Handle of the main window.</param>
    /// <param name="smallestHeight">Value of <see cref="SmallestHeight"/>.</param>
    /// <param name="confirmSessionEnd">Value of <see cref="ConfirmSessionEnd"/>.</param>
    /// <param name="endSession">Value of <see cref="EndSession"/>.</param>
    /// <param name="modalLoopBegins">Value of <see cref="ModalLoopBegins"/>.</param>
    public static void Attach(PlatformWindow window, HWND hwnd, int smallestHeight, Func<bool> confirmSessionEnd, Action endSession, Action modalLoopBegins)
    {
        Window = window;
        SmallestHeight = smallestHeight;
        ConfirmSessionEnd = confirmSessionEnd;
        EndSession = endSession;
        ModalLoopBegins = modalLoopBegins;
        window.IsFrame = point => HitTest(hwnd, point) != null;

        if (!PInvoke.SetWindowSubclass(hwnd, &WndProc, 0, 0))
        {
            throw new InvalidOperationException("Failed to put a window procedure in front of SDL");
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT WndProc(HWND hwnd, uint msg, WPARAM wParam, LPARAM lParam, nuint id, nuint data)
    {
        // Let an exception end the process, unless an error box is open
        try
        {
            return OnMessage(hwnd, msg, wParam, lParam);
        }
        catch (Exception e) when (SdlPlatform.IsBoxOnMainThread)
        {
            // Ending the process would close the box of the first error
            Log.Error(nameof(MainWindowProcedure), string.Create(CultureInfo.InvariantCulture, $"Failed to handle window message {msg} while an error box is open: {e}"));
            return default;
        }
    }

    private static LRESULT OnMessage(HWND hwnd, uint msg, WPARAM wParam, LPARAM lParam)
    {
        if (TitleBarMouse.Handle(hwnd, Window!, msg, wParam, lParam))
        {
            return default;
        }

        if (msg == TaskbarButton.CreatedMessage)
        {
            TaskbarButton.OnCreated(hwnd);
        }

        switch (msg)
        {
            case PInvoke.WM_NCCALCSIZE when wParam == 1:
                RemoveFrame(hwnd, ref ((NCCALCSIZE_PARAMS*)lParam.Value)->rgrc._0);
                return default;

            case PInvoke.WM_WINDOWPOSCHANGING when Window!.WantsFullscreen && !PInvoke.IsIconic(hwnd):
                CoverMonitor(hwnd, ref *(WINDOWPOS*)lParam.Value);
                break;

            // SDL sets the styles of the frame again when a window in fullscreen was maximized or minimized before
            case PInvoke.WM_STYLECHANGING when Window!.WantsFullscreen && (int)wParam.Value == (int)WINDOW_LONG_PTR_INDEX.GWL_STYLE:
                ((STYLESTRUCT*)lParam.Value)->styleNew &= ~(uint)FrameStyles;
                break;

            case PInvoke.WM_NCHITTEST:
                var point = ToPoint(lParam);
                PInvoke.ScreenToClient(hwnd, ref point);

                if (HitTest(hwnd, point) is { } hit)
                {
                    return new LRESULT((nint)hit);
                }

                break;

            case PInvoke.WM_NCRBUTTONUP when wParam == PInvoke.HTCAPTION:
                OpenSystemMenu(hwnd, ToPoint(lParam));
                return default;

            // For AltGr, Windows also holds the left Ctrl key, which SDL leaves out
            case PInvoke.WM_KEYDOWN or PInvoke.WM_SYSKEYDOWN when wParam == (nuint)VIRTUAL_KEY.VK_MENU && IsRightKey(lParam):
                Window!.HasAltGr = PInvoke.GetKeyState((int)VIRTUAL_KEY.VK_LCONTROL) < 0;
                break;

            case PInvoke.WM_SYSCOMMAND when (wParam & 0xFFF0) == PInvoke.SC_KEYMENU && Window!.KeepsSystemKeys:
                return default;

            // SDL ignores Alt+Space, which opens the system menu
            case PInvoke.WM_SYSCOMMAND when (wParam & 0xFFF0) == PInvoke.SC_KEYMENU && lParam == ' ':
                TitleBarMouse.CloseMenus(Window!);
                PInvoke.DefWindowProc(hwnd, msg, wParam, lParam);
                DropPressThatClosedMenu(hwnd);
                return default;

            case PInvoke.WM_SYSCOMMAND when TryChooseSystemMenuItem(wParam):
                return default;

            // The window keeps the focus, but gets no key release until the loop ends
            case PInvoke.WM_ENTERSIZEMOVE or PInvoke.WM_ENTERMENULOOP:
                ModalLoopBegins!();
                break;

            // SDL ignores Alt+F4 when an open menu took the press of Alt
            case PInvoke.WM_SYSKEYDOWN when wParam == (nuint)VIRTUAL_KEY.VK_F4:
                return PInvoke.DefWindowProc(hwnd, msg, wParam, lParam);

            // SDL adds the height of a title bar that the window doesn't have
            case PInvoke.WM_GETDPISCALEDSIZE:
                return PInvoke.DefWindowProc(hwnd, msg, wParam, lParam);

            // SDL agrees without asking, and does nothing when the session ends
            case PInvoke.WM_QUERYENDSESSION:
                var answer = ConfirmSessionEnd!() ? 1 : 0;
                return new LRESULT(answer);

            case PInvoke.WM_ENDSESSION when wParam != 0:
                EndSession!();
                return default;

            // End an open menu or a drag, which keeps RunLoop from closing the app
            case PInvoke.WM_CLOSE:
            case PInvoke.WM_SHOWWINDOW when wParam == 0:
                PInvoke.SendMessage(hwnd, PInvoke.WM_CANCELMODE, 0, 0);
                break;

            case PInvoke.WM_DESTROY:
                PInvoke.RevokeDragDrop(hwnd);
                break;
        }

        var result = PInvoke.DefSubclassProc(hwnd, msg, wParam, lParam);

        switch (msg)
        {
            case PInvoke.WM_GETMINMAXINFO:
                var smallest = GetSmallestSize(Window!.SmallestWidth, PInvoke.GetDpiForWindow(hwnd));
                ((MINMAXINFO*)lParam.Value)->ptMinTrackSize = new Point(smallest);
                break;

            // Request the frame here, because RunLoop gets the SDL event only after a drag.
            // SDL must validate the window first. Otherwise an exception would make Windows
            // repeat WM_PAINT forever and block the error box.
            case PInvoke.WM_PAINT:
                Window!.FrameNeeded?.Invoke();
                break;

            // SDL already knows the new display mode, but RunLoop gets the SDL event only after a drag
            case PInvoke.WM_DISPLAYCHANGE:
                SdlPlatform.UpdateRefreshInterval(Window!);

                if (Window!.WantsFullscreen)
                {
                    PInvoke.GetWindowRect(hwnd, out var covered);
                    MoveWithNewFrame(hwnd, covered);
                }

                break;

            // SDL gives the frame the theme of Windows again
            case PInvoke.WM_SETTINGCHANGE:
                WindowsPlatform.SetFrameTheme(hwnd);
                break;

            case PInvoke.WM_WINDOWPOSCHANGED:
                SdlPlatform.UpdateRefreshInterval(Window!);
                OnWindowPosChanged(hwnd, ((WINDOWPOS*)lParam.Value)->flags);
                TitleBarMouse.OnWindowChanged(hwnd, Window!);
                break;

            // A window that keeps its bounds, such as in fullscreen, gets no WM_WINDOWPOSCHANGED
            case PInvoke.WM_DPICHANGED:
                OnWindowPosChanged(hwnd, default);
                break;
        }

        return result;
    }

    /// <summary>Reads the position of a mouse message, which can be negative.</summary>
    internal static Point ToPoint(LPARAM lParam) => new(unchecked((int)lParam.Value));

    /// <summary>Whether a message is about the right one of two Ctrl or Alt keys, which has the extended flag.</summary>
    private static bool IsRightKey(LPARAM lParam) => (lParam.Value >> 16 & PInvoke.KF_EXTENDED) != 0;

    /// <summary>Gets the smallest size of the window in pixels, frame included.</summary>
    /// <param name="contentWidth">Smallest width of the content at 100% scale.</param>
    /// <param name="dpi">Scale of the window in DPI.</param>
    private static Size GetSmallestSize(float contentWidth, uint dpi)
    {
        var scale = dpi / 96f;
        var frame = PInvoke.GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CXFRAME, dpi);
        var width = (int)MathF.Round(contentWidth * scale) + frame * 2;

        return new Size(width, (int)MathF.Ceiling(SmallestHeight * scale));
    }

    /// <summary>Updates the mouse and the size of the window after a frame with another title bar.</summary>
    public static void OnTitleBarChanged(HWND hwnd)
    {
        TitleBarMouse.OnWindowChanged(hwnd, Window!);

        // Windows chooses the size of a minimized or maximized window
        if (PInvoke.IsIconic(hwnd) || PInvoke.IsZoomed(hwnd))
        {
            return;
        }

        PInvoke.GetWindowRect(hwnd, out var bounds);
        var smallest = GetSmallestSize(Window!.SmallestWidth, PInvoke.GetDpiForWindow(hwnd));

        // The smallest width of a new scale is known only after the first frame
        if (bounds.Width < smallest.Width)
        {
            PInvoke.SetWindowPos(hwnd, HWND.Null, 0, 0, smallest.Width, bounds.Height,
                SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
        }
    }

    /// <summary>Moves a window whose frame has changed. In fullscreen, <see cref="CoverMonitor"/> replaces the bounds.</summary>
    public static void MoveWithNewFrame(HWND hwnd, RECT bounds)
        => PInvoke.SetWindowPos(hwnd, HWND.Null, bounds.X, bounds.Y, bounds.Width, bounds.Height,
            SET_WINDOW_POS_FLAGS.SWP_FRAMECHANGED | SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);

    /// <summary>Replaces the new bounds of a window in fullscreen. Windows can move the window to a monitor with another size or scale.</summary>
    private static void CoverMonitor(HWND hwnd, ref WINDOWPOS position)
    {
        var monitor = PInvoke.MonitorFromWindow(hwnd, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);

        if (!position.flags.HasFlag(SET_WINDOW_POS_FLAGS.SWP_NOMOVE))
        {
            var bounds = new RECT(new Rectangle(position.x, position.y, position.cx, position.cy));
            monitor = PInvoke.MonitorFromRect(bounds, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONEAREST);
        }

        var area = WindowsPlatform.GetMonitorInfo(monitor).rcMonitor;

        (position.x, position.y, position.cx, position.cy) = (area.X, area.Y, area.Width, area.Height);
        position.flags &= ~(SET_WINDOW_POS_FLAGS.SWP_NOMOVE | SET_WINDOW_POS_FLAGS.SWP_NOSIZE);
    }

    /// <summary>Shrinks the window bounds to the content, which starts at the top edge. In fullscreen, both are the same.</summary>
    /// <param name="hwnd">Handle of the window, which already has the new state and scale.</param>
    /// <param name="area">Window bounds on the screen, replaced by the content bounds.</param>
    private static void RemoveFrame(HWND hwnd, ref RECT area)
    {
        if (Window!.WantsFullscreen)
        {
            return;
        }

        var dpi = PInvoke.GetDpiForWindow(hwnd);
        var frameX = PInvoke.GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CXFRAME, dpi);
        var frameY = PInvoke.GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CYFRAME, dpi);

        area.left += frameX;
        area.right -= frameX;
        area.bottom -= frameY;

        if (PInvoke.IsZoomed(hwnd))
        {
            // Windows places the frame and padding of a maximized window outside of the screen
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

    /// <summary>Whether the monitor has an auto-hidden taskbar at the given edge.</summary>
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

    /// <summary>Finds the part of the title bar at a point of the main window.</summary>
    /// <param name="hwnd">Handle of the main window.</param>
    /// <param name="point">Point in pixels of the content.</param>
    /// <returns>Answer to <c>WM_NCHITTEST</c>, or null for the content.</returns>
    internal static uint? HitTest(HWND hwnd, Point point)
    {
        PInvoke.GetClientRect(hwnd, out var client);
        return HitTest(Window!.FindInTitleBar(point), point, client.Width, PInvoke.IsZoomed(hwnd), PInvoke.GetDpiForWindow(hwnd));
    }

    /// <summary>Converts a part of the title bar to the answer for Windows. The edges that resize the window lie above the parts.</summary>
    /// <param name="part">Part of the title bar at the point, in the last presented frame.</param>
    /// <param name="point">Point in pixels of the content, negative over the frame.</param>
    /// <param name="width">Width of the content in pixels.</param>
    /// <param name="isMaximized">Whether the window is maximized, without edges to resize. The top row of pixels moves the window then.</param>
    /// <param name="dpi">Scale of the window in DPI.</param>
    /// <returns>Answer to <c>WM_NCHITTEST</c>, or null where the content gets the mouse.</returns>
    internal static uint? HitTest(TitleBarPart part, Point point, int width, bool isMaximized, uint dpi)
    {
        if (part == TitleBarPart.None)
        {
            return null;
        }

        var frame = PInvoke.GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CXFRAME, dpi);
        var padding = PInvoke.GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CXPADDEDBORDER, dpi);

        if (!isMaximized && point.Y <= padding)
        {
            if (point.X <= frame)
            {
                return PInvoke.HTTOPLEFT;
            }

            return point.X >= width - frame ? PInvoke.HTTOPRIGHT : PInvoke.HTTOP;
        }

        // Check controls before the side edges, because the last tab or arrow button can reach the edge
        if (part == TitleBarPart.Control)
        {
            return null;
        }

        var edge = frame + padding;

        if (!isMaximized && point.X <= edge)
        {
            return PInvoke.HTLEFT;
        }

        if (!isMaximized && point.X >= width - edge)
        {
            return PInvoke.HTRIGHT;
        }

        return part switch
        {
            TitleBarPart.Minimize => PInvoke.HTMINBUTTON,
            TitleBarPart.Maximize => PInvoke.HTMAXBUTTON,
            TitleBarPart.Close => PInvoke.HTCLOSE,
            _ => PInvoke.HTCAPTION,
        };
    }

    /// <summary>Clicks a button of the system. Works while the UI thread is busy.</summary>
    internal static void ClickButton(HWND hwnd, uint button)
    {
        switch (button)
        {
            case PInvoke.HTMINBUTTON:
                PInvoke.ShowWindow(hwnd, SHOW_WINDOW_CMD.SW_MINIMIZE);
                break;

            case PInvoke.HTMAXBUTTON:
                var mode = PInvoke.IsZoomed(hwnd) ? SHOW_WINDOW_CMD.SW_NORMAL : SHOW_WINDOW_CMD.SW_MAXIMIZE;
                PInvoke.ShowWindow(hwnd, mode);
                break;

            case PInvoke.HTCLOSE:
                PInvoke.PostMessage(hwnd, PInvoke.WM_CLOSE, 0, 0);
                break;
        }
    }

    /// <summary>Adds items below a separator at the end of the system menu.</summary>
    internal static void AddSystemMenuItems(HWND hwnd, (string Text, Action Choose)[] items)
    {
        var menu = PInvoke.GetSystemMenu(hwnd, false);
        PInvoke.AppendMenu(menu, MENU_ITEM_FLAGS.MF_SEPARATOR, 0, null);

        for (var i = 0; i < items.Length; i++)
        {
            fixed (char* text = items[i].Text)
            {
                PInvoke.AppendMenu(menu, MENU_ITEM_FLAGS.MF_STRING, (nuint)(FirstMenuItem + i * MenuItemStep), text);
            }
        }

        SystemMenuItems = items;
    }

    /// <summary>Runs an item of <see cref="SystemMenuItems"/>.</summary>
    /// <param name="command">Command of a <c>WM_SYSCOMMAND</c>, whose lowest four bits belong to Windows.</param>
    /// <returns>False for a command of Windows.</returns>
    private static bool TryChooseSystemMenuItem(nuint command)
    {
        var index = ((int)command - FirstMenuItem) / MenuItemStep;

        if ((int)command < FirstMenuItem || index >= SystemMenuItems.Length)
        {
            return false;
        }

        SystemMenuItems[index].Choose();
        return true;
    }

    /// <summary>Shows the system menu at a point on the screen, and runs the chosen item.</summary>
    internal static void OpenSystemMenu(HWND hwnd, Point point)
    {
        var menu = PInvoke.GetSystemMenu(hwnd, false);
        var isMaximized = PInvoke.IsZoomed(hwnd);

        // Windows updates the items only for a menu that Windows opens
        SetEnabled(menu, PInvoke.SC_RESTORE, isMaximized);
        SetEnabled(menu, PInvoke.SC_MOVE, true);
        SetEnabled(menu, PInvoke.SC_SIZE, !isMaximized);
        SetEnabled(menu, PInvoke.SC_MAXIMIZE, !isMaximized);

        var command = PInvoke.TrackPopupMenu(menu, TRACK_POPUP_MENU_FLAGS.TPM_RETURNCMD, point.X, point.Y, 0, hwnd);
        DropPressThatClosedMenu(hwnd);

        if (command != 0)
        {
            PInvoke.SendMessage(hwnd, PInvoke.WM_SYSCOMMAND, (WPARAM)(uint)command.Value, 0);
        }
    }

    /// <summary>Drops the click on the content that has just closed a menu. Otherwise a click on the logo would open the menu again.</summary>
    private static void DropPressThatClosedMenu(HWND hwnd)
        => PInvoke.PeekMessage(out _, hwnd, PInvoke.WM_LBUTTONDOWN, PInvoke.WM_RBUTTONDOWN, PEEK_MESSAGE_REMOVE_TYPE.PM_REMOVE);

    private static void SetEnabled(HMENU menu, uint command, bool isEnabled)
    {
        var state = isEnabled ? MENU_ITEM_FLAGS.MF_ENABLED : MENU_ITEM_FLAGS.MF_GRAYED;
        PInvoke.EnableMenuItem(menu, command, state);
    }

    /// <summary>Blocks until the screen shows a new frame, after the window was resized, scaled, shown or restored.</summary>
    private static void OnWindowPosChanged(HWND hwnd, SET_WINDOW_POS_FLAGS flags)
    {
        var window = Window!;
        var wasMinimized = window.IsMinimized;
        window.IsMinimized = PInvoke.IsIconic(hwnd);

        if (window.IsMinimized)
        {
            if (!wasMinimized)
            {
                // The UI thread deletes the pictures of hidden viewers in the next frame
                window.FrameNeeded?.Invoke();
            }

            return;
        }

        PInvoke.GetClientRect(hwnd, out var client);
        var size = new Size(client.Width, client.Height);
        var scale = PInvoke.GetDpiForWindow(hwnd) / 96f;
        var isMaximized = PInvoke.IsZoomed(hwnd);
        var isShown = wasMinimized || flags.HasFlag(SET_WINDOW_POS_FLAGS.SWP_SHOWWINDOW);

        // The window can have had the size of fullscreen before
        var hasNewState = isMaximized != window.IsMaximized || window.WantsFullscreen != window.HasFullscreenSize;

        if (size == window.Size && scale == window.Scale && !hasNewState && !isShown)
        {
            return;
        }

        TitleBarMouse.OnResizing(hwnd, window);
        window.IsMaximized = isMaximized;
        window.RequestFrame(size, scale);

        if (PInvoke.IsWindowVisible(hwnd))
        {
            WindowsPlatform.WaitForFrame(window);

            // Wait for the compositor, or Windows moves the window again before the frame is visible
            PInvoke.DwmFlush();
        }
    }
}
