using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using Source2Viewer.UI.Base;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.System.LibraryLoader;
using Windows.Win32.System.Memory;
using Windows.Win32.System.Ole;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Source2Viewer.Platform;

/// <summary>First place and smallest size of the main window, waking the main thread and its waits for the UI thread, and the clipboard.</summary>
[SupportedOSPlatform("windows10.0.19041")]
internal sealed unsafe class WindowsPlatform : SdlPlatform
{
    /// <summary>The main window as its window procedure needs it, which is static.</summary>
    private static PlatformWindow? MainWindow;

    /// <summary>Smallest size of the main window at 100% scale, frame included.</summary>
    private static Size MainWindowMinimumSize;

    /// <summary>Longest time that the main thread waits for a frame, in milliseconds.</summary>
    private const uint FrameTimeout = 50;

    private readonly MessageWindow MessageWindow;

    /// <inheritdoc cref="SdlPlatform(Func{string, bool})"/>
    public WindowsPlatform(Func<string, bool> skipOutsideChange) : base(skipOutsideChange)
    {
        MessageWindow = new MessageWindow(Queue);
    }

    /// <summary>Stops system DLLs that are requested by name from being hijacked by a copy next to the exe.</summary>
    public static void LimitDllFolders() => PInvoke.SetDefaultDllDirectories(LOAD_LIBRARY_FLAGS.LOAD_LIBRARY_SEARCH_SYSTEM32);

    protected override void WakeMain() => MessageWindow.Wake();

    /// <summary>Makes the hidden main window in the center of the monitor with the pointer.</summary>
    /// <param name="title">Text of its title bar.</param>
    /// <param name="size">First size at 100% scale, frame included.</param>
    /// <param name="minimumSize">Smallest size at 100% scale, frame included.</param>
    /// <param name="isAutomated">Fills the primary monitor instead, and shows behind all other windows without the focus.</param>
    public PlatformWindow CreateMainWindow(string title, Size size, Size minimumSize, bool isAutomated)
    {
        var window = CreateHiddenWindow(title);
        var hwnd = (HWND)GetSystemHandle(window);

        MainWindow = window;
        MainWindowMinimumSize = minimumSize;

        if (!PInvoke.SetWindowSubclass(hwnd, &MainWndProc, 0, 0))
        {
            throw new InvalidOperationException("Failed to put a window procedure in front of SDL");
        }

        if (isAutomated)
        {
            FillBehindOthers(hwnd);
        }
        else
        {
            PlaceInCenter(hwnd, size);
        }

        return window;
    }

    private static void PlaceInCenter(HWND hwnd, Size size)
    {
        PInvoke.GetCursorPos(out var pointer);
        var workArea = GetWorkArea(pointer);

        // It has the scale of that monitor only once it is there
        PInvoke.SetWindowPos(hwnd, HWND.Null, workArea.left, workArea.top, 0, 0,
            SET_WINDOW_POS_FLAGS.SWP_NOSIZE | SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);

        var scaled = Scale(size, hwnd);

        // Keep the title bar on the screen when the window is larger than the work area
        var left = Math.Max(workArea.left, workArea.left + (workArea.Width - scaled.Width) / 2);
        var top = Math.Max(workArea.top, workArea.top + (workArea.Height - scaled.Height) / 2);

        PInvoke.SetWindowPos(hwnd, HWND.Null, left, top, scaled.Width, scaled.Height,
            SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
    }

    /// <summary>Fills the work area of the primary monitor. It isn't maximized, because Windows activates a window that it shows maximized.</summary>
    private static void FillBehindOthers(HWND hwnd)
    {
        // The primary monitor has the origin
        var workArea = GetWorkArea(default);

        PInvoke.SetWindowPos(hwnd, HWND.HWND_BOTTOM, workArea.left, workArea.top, workArea.Width, workArea.Height, SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
        ShowWindowsWithoutFocus();
    }

    /// <summary>The monitor with this point without its taskbar, or the primary one.</summary>
    private static RECT GetWorkArea(Point point)
    {
        var monitor = PInvoke.MonitorFromPoint(point, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTOPRIMARY);
        var info = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        PInvoke.GetMonitorInfo(monitor, ref info);
        return info.rcWork;
    }

    /// <summary>Multiplies a size at 100% with the scale of the monitor that the window is on.</summary>
    private static Size Scale(Size size, HWND hwnd)
    {
        var dpi = (int)PInvoke.GetDpiForWindow(hwnd);
        return new Size(size.Width * dpi / 96, size.Height * dpi / 96);
    }

    /// <summary>Comes in front of the window procedure of SDL.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT MainWndProc(HWND hwnd, uint msg, WPARAM wParam, LPARAM lParam, nuint id, nuint data)
    {
        var result = PInvoke.DefSubclassProc(hwnd, msg, wParam, lParam);

        // An exception ends the process, as it does on any other thread
        try
        {
            if (msg == PInvoke.WM_GETMINMAXINFO)
            {
                var minimum = Scale(MainWindowMinimumSize, hwnd);
                ((MINMAXINFO*)lParam.Value)->ptMinTrackSize = new Point(minimum);
            }
            else if (msg == PInvoke.WM_WINDOWPOSCHANGED)
            {
                OnWindowPosChanged(hwnd, ((WINDOWPOS*)lParam.Value)->flags);
            }
        }
        catch (Exception e) when (IsBoxOnMainThread)
        {
            // It would take away the box of the error before
            Log.Error(nameof(WindowsPlatform), $"Failed to handle window message {msg} while an error box is open: {e}");
        }

        return result;
    }

    /// <summary>Holds Windows until the window has a frame of its new size, or its first one after it was hidden or minimized.</summary>
    private static void OnWindowPosChanged(HWND hwnd, SET_WINDOW_POS_FLAGS flags)
    {
        var window = MainWindow!;
        var wasMinimized = window.IsMinimized;
        window.IsMinimized = PInvoke.IsIconic(hwnd);

        if (window.IsMinimized)
        {
            return;
        }

        PInvoke.GetClientRect(hwnd, out var client);
        var size = new Size(client.Width, client.Height);
        var isShown = wasMinimized || flags.HasFlag(SET_WINDOW_POS_FLAGS.SWP_SHOWWINDOW);

        if (size == window.Size && !isShown)
        {
            return;
        }

        window.RequestFrame(size);

        if (PInvoke.IsWindowVisible(hwnd))
        {
            WaitForFrame(window);
        }
    }

    /// <summary>Waits until the requested frame was presented. A busy UI thread holds the main thread only for a moment.</summary>
    internal static void WaitForFrame(PlatformWindow window) => WaitWithoutMessages(window.FramePresented, FrameTimeout);

    protected override void WaitWithoutMessages(Task task) => WaitWithoutMessages(((IAsyncResult)task).AsyncWaitHandle, PInvoke.INFINITE);

    private static void WaitWithoutMessages(WaitHandle handle, uint milliseconds)
    {
        // WaitOne would handle window messages meanwhile, such as the next size, and lose others, such as Alt+F4
        PInvoke.WaitForSingleObject((HANDLE)handle.SafeWaitHandle.DangerousGetHandle(), milliseconds);
        GC.KeepAlive(handle);
    }

    protected override string? TrySetClipboardText(string text)
    {
        // SDL could not copy the error of a start in which it fails
        if (!PInvoke.OpenClipboard(MessageWindow.Handle))
        {
            return Marshal.GetLastPInvokeErrorMessage();
        }

        try
        {
            PInvoke.EmptyClipboard();

            var terminated = text + '\0';
            var memory = PInvoke.GlobalAlloc(GLOBAL_ALLOC_FLAGS.GMEM_MOVEABLE, (nuint)(terminated.Length * sizeof(char)));
            terminated.CopyTo(new Span<char>(PInvoke.GlobalLock(memory), terminated.Length));
            PInvoke.GlobalUnlock(memory);

            // Windows owns the memory from here on, unless this fails
            if (PInvoke.SetClipboardData((uint)CLIPBOARD_FORMAT.CF_UNICODETEXT, (HANDLE)memory.Value).IsNull)
            {
                var error = Marshal.GetLastPInvokeErrorMessage();
                PInvoke.GlobalFree(memory);
                return error;
            }

            return null;
        }
        finally
        {
            PInvoke.CloseClipboard();
        }
    }

    public override void Dispose()
    {
        base.Dispose();
        MessageWindow.Dispose();
    }
}
