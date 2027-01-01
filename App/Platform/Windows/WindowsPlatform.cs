using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using SkiaSharp;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.Storage.FileSystem;
using Windows.Win32.System.LibraryLoader;
using Windows.Win32.System.Memory;
using Windows.Win32.System.Ole;
using Windows.Win32.UI.WindowsAndMessaging;

namespace ValveResourceFormat.App.Platform;

/// <summary>Main window placement, clipboard, and waking and blocking of the main thread on Windows.</summary>
[SupportedOSPlatform("windows10.0.19041")]
internal sealed unsafe class WindowsPlatform : SdlPlatform
{
    /// <summary>Number of wheel lines that stands for a page, <c>WHEEL_PAGESCROLL</c>.</summary>
    private const uint WholePage = uint.MaxValue;

    /// <summary>Largest difference between two equal refresh intervals, as a fraction. Each API rounds differently.</summary>
    private const double LargestIntervalDifference = 0.01;

    private readonly MessageWindow MessageWindow;

    /// <summary>Whether an agent drives the app, whose window never takes the focus by itself. Set before the window shows.</summary>
    private bool StaysBehindOthers;

    /// <summary>Title of the hidden window by which <see cref="SecondStart"/> finds the running app.</summary>
    public required string FileWindowTitle { get; init; }

    private readonly Lock PlacementLock = new();

    /// <summary>Placement of the main window before fullscreen, or null outside of it. Guarded by <see cref="PlacementLock"/>.</summary>
    private WINDOWPLACEMENT? PlacementBefore;

    /// <summary>Style of the main window before fullscreen. Main thread only.</summary>
    private WINDOW_STYLE StyleBefore;

    /// <summary>Bounds on the screen before fullscreen, also of a snapped window. Main thread only.</summary>
    private RECT BoundsBefore;

    public override InputSettings InputSettings
    {
        get
        {
            var width = PInvoke.GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CXDOUBLECLK, 96);
            var height = PInvoke.GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CYDOUBLECLK, 96);
            var blinkTime = PInvoke.GetCaretBlinkTime();
            var isBlinking = blinkTime is not (0 or PInvoke.INFINITE);

            return new InputSettings(
                TimeSpan.FromMilliseconds(PInvoke.GetDoubleClickTime()),
                new Size(width, height),
                isBlinking ? TimeSpan.FromMilliseconds(blinkTime) : null)
            {
                DragDistance = PInvoke.GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CXDRAG, 96),
                HoverTime = TimeSpan.FromMilliseconds(GetParameter(SYSTEM_PARAMETERS_INFO_ACTION.SPI_GETMOUSEHOVERTIME)),
                RepeatDelay = ToRepeatDelay(GetParameter(SYSTEM_PARAMETERS_INFO_ACTION.SPI_GETKEYBOARDDELAY)),
                RepeatInterval = ToRepeatInterval(GetParameter(SYSTEM_PARAMETERS_INFO_ACTION.SPI_GETKEYBOARDSPEED)),
                WheelLines = ToWheelLines(GetParameter(SYSTEM_PARAMETERS_INFO_ACTION.SPI_GETWHEELSCROLLLINES)),
                RunsTransitions = GetParameter(SYSTEM_PARAMETERS_INFO_ACTION.SPI_GETCLIENTAREAANIMATION) != 0,
            };
        }
    }

    /// <summary>Converts a delay from 0 to 3, which stands for 250 to 1000 ms.</summary>
    private static TimeSpan ToRepeatDelay(uint delay) => TimeSpan.FromMilliseconds((delay + 1) * 250);

    /// <summary>Converts a speed from 0 to 31, which stands for 2.5 to 30 repeats per second.</summary>
    private static TimeSpan ToRepeatInterval(uint speed) => TimeSpan.FromSeconds(1 / float.Lerp(2.5f, 30, speed / 31f));

    /// <summary>Converts the lines of a notch, or <see cref="WholePage"/> to null.</summary>
    private static int? ToWheelLines(uint lines) => lines == WholePage ? null : (int)lines;

    /// <summary>Reads a setting of the system that is a number or a flag.</summary>
    private static uint GetParameter(SYSTEM_PARAMETERS_INFO_ACTION action)
    {
        uint value = 0;
        PInvoke.SystemParametersInfo(action, 0, &value, 0);
        return value;
    }

    /// <inheritdoc cref="SdlPlatform(Func{string, bool})"/>
    public WindowsPlatform(Func<string, bool> skipOutsideChange) : base(skipOutsideChange)
    {
        MessageWindow = new MessageWindow(Queue);
    }

    /// <summary>Prevents a DLL next to the exe from hijacking a system DLL that is loaded by name.</summary>
    public static void LimitDllFolders()
    {
        // For a DllImport, .NET tries the folder of the exe first, even with DllImportSearchPath.System32.
        // Load by name, because a full path would load a second comctl32.dll and not the one of the manifest.
        NativeLibrary.SetDllImportResolver(typeof(PInvoke).Assembly, static (name, _, _) => NativeLibrary.Load(name));

        PInvoke.SetDefaultDllDirectories(LOAD_LIBRARY_FLAGS.LOAD_LIBRARY_SEARCH_SYSTEM32);
    }

    /// <summary>Marks a file for deletion at the next start of Windows. Needs administrator rights, and does nothing without them.</summary>
    public static void DeleteAtNextStart(string path) => PInvoke.MoveFileEx(path, null, MOVE_FILE_FLAGS.MOVEFILE_DELAY_UNTIL_REBOOT);

    protected override void WakeMain() => MessageWindow.Wake();

    public override bool DrawsTitleBar => true;

    /// <summary>
    /// Creates the hidden main window, at the saved place or centered on the monitor with the pointer.
    /// An automated window fills the primary monitor behind all others, with a colored border.
    /// </summary>
    /// <inheritdoc/>
    public override PlatformWindow CreateMainWindow(string title, Size size, int smallestHeight, bool isAutomated, WindowPlacement? placement)
    {
        var window = CreateHiddenWindow(title);
        var hwnd = (HWND)window.SystemHandle;

        MainWindowProcedure.Attach(window, hwnd, smallestHeight, () => ConfirmSessionEnd(window), () => EndSession(window), () => OnModalLoop(window));

        // The first frame of a new size can come after WaitForFrame has given up
        window.TitleBarChanged = () => Queue.Post(() => MainWindowProcedure.OnTitleBarChanged(hwnd));

        DropTarget.Register(hwnd, window);
        SetFrameTheme(hwnd);

        StaysBehindOthers = isAutomated;

        if (isAutomated)
        {
            FillBehindOthers(hwnd);
            SetBorderColor(hwnd, Theme.Current.Accent);
        }
        else if (placement is { } saved)
        {
            Place(hwnd, saved.Bounds);

            if (saved.IsMaximized)
            {
                MaximizeWhenShown(window);
            }
        }
        else
        {
            PlaceInCenter(hwnd, size);
        }

        return window;
    }

    public override void ShowWindow(PlatformWindow window)
    {
        // Changes no value, but without the call Windows 11 draws a maximized window too high while it opens.
        // https://issues.chromium.org/issues/413062263
        Queue.Post(() => PInvoke.SetWindowDisplayAffinity((HWND)window.SystemHandle, WINDOW_DISPLAY_AFFINITY.WDA_NONE));

        base.ShowWindow(window);
    }

    public override void RestoreWindow(PlatformWindow window)
    {
        if (!StaysBehindOthers)
        {
            base.RestoreWindow(window);
            return;
        }

        Queue.Post(() =>
        {
            if (window.IsMinimized)
            {
                PInvoke.ShowWindow((HWND)window.SystemHandle, SHOW_WINDOW_CMD.SW_SHOWNOACTIVATE);
            }
        });
    }

    public override WindowPlacement? GetPlacement(PlatformWindow window)
    {
        WINDOWPLACEMENT? before;

        lock (PlacementLock)
        {
            before = PlacementBefore;
        }

        if ((before ?? ReadPlacement((HWND)window.SystemHandle)) is not { } placement)
        {
            return null;
        }

        var minimizedFromMaximized = placement.showCmd == SHOW_WINDOW_CMD.SW_SHOWMINIMIZED && placement.flags.HasFlag(WINDOWPLACEMENT_FLAGS.WPF_RESTORETOMAXIMIZED);
        var isMaximized = placement.showCmd == SHOW_WINDOW_CMD.SW_SHOWMAXIMIZED || minimizedFromMaximized;

        return new WindowPlacement(placement.rcNormalPosition, isMaximized);
    }

    public override void SetFullscreen(PlatformWindow window, bool isFullscreen) => Queue.Post(() =>
    {
        // Don't use SDL, which adds the height of the missing title bar, and shows other sizes meanwhile
        if (isFullscreen)
        {
            EnterFullscreen(window);
        }
        else
        {
            LeaveFullscreen(window);
        }
    });

    private void EnterFullscreen(PlatformWindow window)
    {
        var hwnd = (HWND)window.SystemHandle;

        lock (PlacementLock)
        {
            PlacementBefore = ReadPlacement(hwnd);
        }

        PInvoke.GetWindowRect(hwnd, out BoundsBefore);
        StyleBefore = (WINDOW_STYLE)PInvoke.GetWindowLong(hwnd, WINDOW_LONG_PTR_INDEX.GWL_STYLE);

        // MainWindowProcedure takes the frame out of each style that is set in fullscreen
        window.WantsFullscreen = true;
        SetStyle(hwnd, StyleBefore);
        MainWindowProcedure.MoveWithNewFrame(hwnd, BoundsBefore);
    }

    private void LeaveFullscreen(PlatformWindow window)
    {
        var hwnd = (HWND)window.SystemHandle;

        window.WantsFullscreen = false;

        // Keep the other styles, because a native dialog can have disabled the window meanwhile
        var style = (WINDOW_STYLE)PInvoke.GetWindowLong(hwnd, WINDOW_LONG_PTR_INDEX.GWL_STYLE);
        var frameBefore = StyleBefore & MainWindowProcedure.FrameStyles;
        SetStyle(hwnd, (style & ~MainWindowProcedure.FrameStyles) | frameBefore);
        MainWindowProcedure.MoveWithNewFrame(hwnd, BoundsBefore);

        // Set the size again, because a monitor with another scale has resized the window
        MainWindowProcedure.MoveWithNewFrame(hwnd, BoundsBefore);

        var isOffScreen = PInvoke.MonitorFromRect(BoundsBefore, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTONULL).IsNull;

        // Gives a maximized window its usual bounds again, and moves one back into view whose monitor is gone
        if (PlacementBefore is { } placement && (isOffScreen || placement.showCmd == SHOW_WINDOW_CMD.SW_SHOWMAXIMIZED))
        {
            PInvoke.SetWindowPlacement(hwnd, placement);
        }

        lock (PlacementLock)
        {
            PlacementBefore = null;
        }
    }

    private static void SetStyle(HWND hwnd, WINDOW_STYLE style) => PInvoke.SetWindowLong(hwnd, WINDOW_LONG_PTR_INDEX.GWL_STYLE, (int)style);

    /// <summary>Reads the current place and state of a window, or returns null after an error.</summary>
    private static WINDOWPLACEMENT? ReadPlacement(HWND hwnd)
    {
        var placement = new WINDOWPLACEMENT { length = (uint)sizeof(WINDOWPLACEMENT) };
        return PInvoke.GetWindowPlacement(hwnd, ref placement) ? placement : null;
    }

    /// <summary>Moves the hidden window to a place from <see cref="GetPlacement"/>. Windows moves one that would be off all screens back into view.</summary>
    private static void Place(HWND hwnd, Rectangle bounds)
    {
        var placement = new WINDOWPLACEMENT
        {
            length = (uint)sizeof(WINDOWPLACEMENT),
            showCmd = SHOW_WINDOW_CMD.SW_HIDE,
            rcNormalPosition = new RECT(bounds),
        };

        PInvoke.SetWindowPlacement(hwnd, placement);

        // Set the size again, because a monitor with another scale has resized the window
        PInvoke.SetWindowPlacement(hwnd, placement);
    }

    /// <summary>Moves the hidden window to the center of the monitor with the pointer. The work area limits the size.</summary>
    /// <param name="hwnd">Window to move.</param>
    /// <param name="size">Size at 100% scale, frame included.</param>
    private static void PlaceInCenter(HWND hwnd, Size size)
    {
        PInvoke.GetCursorPos(out var pointer);
        var workArea = GetWorkArea(pointer);

        // Move the window to the monitor first, to get the scale of the monitor
        PInvoke.SetWindowPos(hwnd, HWND.Null, workArea.left, workArea.top, 0, 0,
            SET_WINDOW_POS_FLAGS.SWP_NOSIZE | SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);

        var scaled = Scale(size, PInvoke.GetDpiForWindow(hwnd));

        var width = Math.Min(scaled.Width, workArea.Width);
        var height = Math.Min(scaled.Height, workArea.Height);
        var left = workArea.left + (workArea.Width - width) / 2;
        var top = workArea.top + (workArea.Height - height) / 2;

        PInvoke.SetWindowPos(hwnd, HWND.Null, left, top, width, height,
            SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
    }

    /// <summary>Fills the work area of the primary monitor. Doesn't maximize, because Windows activates a window that is shown maximized.</summary>
    private static void FillBehindOthers(HWND hwnd)
    {
        // The primary monitor contains the origin
        var workArea = GetWorkArea(default);

        PInvoke.SetWindowPos(hwnd, HWND.HWND_BOTTOM, workArea.left, workArea.top, workArea.Width, workArea.Height, SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE);
        ShowWindowsWithoutFocus();
    }

    public override void UpdateFrameTheme(PlatformWindow window) => Queue.Post(() => SetFrameTheme((HWND)window.SystemHandle));

    /// <summary>Makes Windows draw the frame of the window in <see cref="Theme.Current"/>.</summary>
    internal static void SetFrameTheme(HWND hwnd)
    {
        BOOL isDark = Theme.Current == Theme.Dark;
        PInvoke.DwmSetWindowAttribute(hwnd, DWMWINDOWATTRIBUTE.DWMWA_USE_IMMERSIVE_DARK_MODE, &isDark, (uint)sizeof(BOOL));
    }

    public override void RaiseWindow(PlatformWindow window)
    {
        RestoreWindow(window);

        // An open file dialog has to get the focus, because the window below takes no input
        Queue.Post(() => PInvoke.SetForegroundWindow(PInvoke.GetLastActivePopup((HWND)window.SystemHandle)));
    }

    public override void TakeFiles(Action<string[]>? open) => Queue.Post(() =>
    {
        if (open == null)
        {
            MessageWindow.StopTakingFiles();
            return;
        }

        MessageWindow.TakeFiles(FileWindowTitle, files =>
        {
            if (IsErrorShown)
            {
                return false;
            }

            open(files);
            return true;
        });
    });

    public override void SetTaskbarBadge(PlatformWindow window, TaskbarBadge? badge)
        => Queue.Post(() => TaskbarButton.SetBadge((HWND)window.SystemHandle, badge));

    /// <summary>Colors the border of the window. Only Windows 11 draws the color.</summary>
    private static void SetBorderColor(HWND hwnd, Color color)
    {
        var value = ColorTranslator.ToWin32(color);
        PInvoke.DwmSetWindowAttribute(hwnd, DWMWINDOWATTRIBUTE.DWMWA_BORDER_COLOR, &value, sizeof(int));
    }

    /// <summary>Gets the work area of the monitor that contains the point, or of the primary monitor.</summary>
    private static RECT GetWorkArea(Point point)
        => GetMonitorInfo(PInvoke.MonitorFromPoint(point, MONITOR_FROM_FLAGS.MONITOR_DEFAULTTOPRIMARY)).rcWork;

    internal static MONITORINFO GetMonitorInfo(HMONITOR monitor)
    {
        var info = new MONITORINFO { cbSize = (uint)sizeof(MONITORINFO) };
        PInvoke.GetMonitorInfo(monitor, ref info);
        return info;
    }

    /// <summary>Converts the size of a window from 100% scale to pixels, rounded up.</summary>
    private static Size Scale(Size size, uint dpi)
    {
        var scaled = new SizeF(size.Width * dpi / 96f, size.Height * dpi / 96f);
        return Size.Ceiling(scaled);
    }

    public override TimeSpan? FindRefresh(PlatformWindow window, TimeSpan time)
    {
        var info = new DWM_TIMING_INFO { cbSize = (uint)sizeof(DWM_TIMING_INFO) };

        if (PInvoke.DwmGetCompositionTimingInfo(HWND.Null, &info).Failed)
        {
            return null;
        }

        var refresh = Stopwatch.GetElapsedTime(0, (long)info.qpcVBlank);
        var interval = Stopwatch.GetElapsedTime(0, (long)info.qpcRefreshPeriod);

        if (Math.Abs(interval / window.RefreshInterval - 1) > LargestIntervalDifference)
        {
            return null;
        }

        return refresh + Math.Round((time - refresh) / interval) * interval;
    }

    /// <summary>Waits until the requested frame was presented, or until <see cref="FrameTimeout"/> while the UI thread is busy.</summary>
    internal static void WaitForFrame(PlatformWindow window) => WaitWithoutMessages(window.FramePresented, FrameTimeout);

    protected override void WaitWithoutMessages(Task task) => WaitWithoutMessages(((IAsyncResult)task).AsyncWaitHandle, PInvoke.INFINITE);

    private static void WaitWithoutMessages(WaitHandle handle, uint milliseconds)
    {
        // WaitOne would handle some window messages, such as the next size, and lose others, such as Alt+F4
        PInvoke.WaitForSingleObject((HANDLE)handle.SafeWaitHandle.DangerousGetHandle(), milliseconds);
        GC.KeepAlive(handle);
    }

    public override void OpenSystemMenu(PlatformWindow window, Point position)
    {
        Queue.Post(() =>
        {
            var hwnd = (HWND)window.SystemHandle;
            PInvoke.ClientToScreen(hwnd, ref position);
            MainWindowProcedure.OpenSystemMenu(hwnd, position);
        });
    }

    public override void AddSystemMenuItems(PlatformWindow window, params (string Text, Action Choose)[] items)
        => MainWindowProcedure.AddSystemMenuItems((HWND)window.SystemHandle, items);

    protected override void SelectInFileManager(string path)
    {
        // With the full path, or Windows first searches the folder of the app and the current one
        var explorer = Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
        Process.StartAndForget(new ProcessStartInfo(explorer, $"/select, \"{path}\""));
    }

    public override bool CanPickColor => true;

    protected override Task<Color?> StartPicking(PlatformWindow window, Action<Color> pointed, CancellationToken cancellationToken)
        => EyedropperWindow.Pick((HWND)window.SystemHandle, Queue, pointed, cancellationToken);

    protected override bool HasSystemClipboardText => PInvoke.IsClipboardFormatAvailable((uint)CLIPBOARD_FORMAT.CF_UNICODETEXT);

    protected override string? TrySetClipboardText(string text)
    {
        // Don't use SDL, which can't copy an error when SDL itself failed to start
        var terminated = text + '\0';
        var data = MemoryMarshal.AsBytes(terminated.AsSpan()).ToArray();
        return TrySetClipboard(CLIPBOARD_FORMAT.CF_UNICODETEXT, data);
    }

    protected override Func<string?> PrepareClipboardPicture(SKBitmap picture)
    {
        var bitmap = DeviceIndependentBitmap.Encode(picture);
        var png = EncodePng(picture);

        return () => TrySetClipboard(CLIPBOARD_FORMAT.CF_DIB, bitmap, png);
    }

    /// <summary>Replaces the content of the clipboard.</summary>
    /// <param name="format">Format of the data.</param>
    /// <param name="data">Content for every program.</param>
    /// <param name="png">The same content as a PNG file, or null for a text.</param>
    /// <returns>Reason why the copy failed, or null.</returns>
    private string? TrySetClipboard(CLIPBOARD_FORMAT format, byte[] data, byte[]? png = null)
    {
        if (!PInvoke.OpenClipboard(MessageWindow.Handle))
        {
            return Marshal.GetLastPInvokeErrorMessage();
        }

        try
        {
            PInvoke.EmptyClipboard();

            var error = TrySetClipboardData((uint)format, data);

            if (error == null && png != null)
            {
                // Keeps the transparency, which the bitmap loses
                error = TrySetClipboardData(PInvoke.RegisterClipboardFormat("PNG"), png);
            }

            return error;
        }
        finally
        {
            PInvoke.CloseClipboard();
        }
    }

    /// <summary>Adds one format to the open clipboard.</summary>
    /// <returns>Reason why that failed, or null.</returns>
    private static string? TrySetClipboardData(uint format, byte[] data)
    {
        var memory = PInvoke.GlobalAlloc(GLOBAL_ALLOC_FLAGS.GMEM_MOVEABLE, (nuint)data.Length);

        if (memory.IsNull)
        {
            return Marshal.GetLastPInvokeErrorMessage();
        }

        data.CopyTo(new Span<byte>(PInvoke.GlobalLock(memory), data.Length));
        PInvoke.GlobalUnlock(memory);

        // Windows owns the memory once SetClipboardData succeeds
        if (PInvoke.SetClipboardData(format, (HANDLE)memory.Value).IsNull)
        {
            var error = Marshal.GetLastPInvokeErrorMessage();
            PInvoke.GlobalFree(memory);
            return error;
        }

        return null;
    }

    protected override (string Text, string? Error) TryGetClipboardText()
    {
        // Don't use SDL, which gives an empty text while another program holds the clipboard
        if (!PInvoke.OpenClipboard(MessageWindow.Handle))
        {
            return (string.Empty, Marshal.GetLastPInvokeErrorMessage());
        }

        try
        {
            if (!HasSystemClipboardText)
            {
                return (string.Empty, null);
            }

            // Windows owns the memory
            var memory = (HGLOBAL)PInvoke.GetClipboardData((uint)CLIPBOARD_FORMAT.CF_UNICODETEXT).Value;

            if (memory.IsNull)
            {
                return (string.Empty, Marshal.GetLastPInvokeErrorMessage());
            }

            var characters = new ReadOnlySpan<char>(PInvoke.GlobalLock(memory), (int)(PInvoke.GlobalSize(memory) / sizeof(char)));
            var end = characters.IndexOf('\0');

            if (end >= 0)
            {
                characters = characters[..end];
            }

            var text = characters.ToString();
            PInvoke.GlobalUnlock(memory);
            return (text, null);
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
