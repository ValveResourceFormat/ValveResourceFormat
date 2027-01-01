using System.ComponentModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.IO;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using SDL;
using SkiaSharp;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using static SDL.SDL3;

namespace ValveResourceFormat.App.Platform;

/// <summary>Main window, clipboard, file manager, and waking and blocking of the main thread on Linux.</summary>
[SupportedOSPlatform("linux")]
internal sealed unsafe class LinuxPlatform : SdlPlatform
{
    /// <summary>Width and height of the window icon in pixels. Desktops scale the icon down.</summary>
    private const int IconSize = 128;

    /// <summary>Longest wait for the last saves after the loss of the display, in milliseconds.</summary>
    private const int SavingTimeout = 2000;

    /// <summary>Main window, or null until <see cref="CreateMainWindow"/>.</summary>
    [SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "Disposed with all other windows")]
    private PlatformWindow? MainWindow;

    /// <summary>Smallest height of the main window at 100% scale.</summary>
    private int SmallestHeight;

    /// <summary>Last size passed to <c>SDL_SetWindowMinimumSize</c>.</summary>
    private Size SmallestSize;

    private readonly Lock BoundsLock = new();

    /// <summary>Last place of the main window while neither minimized, maximized nor in fullscreen. Wayland only tells the size. Guarded by <see cref="BoundsLock"/>.</summary>
    private Rectangle NormalBounds;

    /// <summary>Whether the main window has entered fullscreen since the last <see cref="SetFullscreen"/>, or was in fullscreen already.</summary>
    private bool IsFullscreenConfirmed;

    /// <summary>Whether the clipboard has a text. Any thread reads this, but only the main thread can ask SDL.</summary>
    private volatile bool HasText;

    /// <summary>Files or lines of text of the current drop so far.</summary>
    private readonly List<string> DroppedPaths = [];

    /// <summary>Whether <see cref="DroppedPaths"/> are lines of text. SDL never mixes both in a drop.</summary>
    private bool IsDroppedText;

    /// <summary>Socket for the files of later starts, or null while the app takes none.</summary>
    private FileListener? Listener;

    /// <summary>Folder for the socket of the <see cref="FileListener"/>.</summary>
    public required string SocketFolder { get; init; }

    /// <summary>Icon of the main window.</summary>
    public required Icon Icon { get; init; }

    // TODO: Ask the desktop for these values
    public override InputSettings InputSettings { get; } = new(TimeSpan.FromMilliseconds(500), new Size(4, 4), TimeSpan.FromMilliseconds(530))
    {
        DragDistance = 4,
        HoverTime = TimeSpan.FromMilliseconds(400),
        RepeatDelay = TimeSpan.FromMilliseconds(500),
        RepeatInterval = TimeSpan.FromMilliseconds(33),
        WheelLines = 3,
        RunsTransitions = true,
    };

    public override bool DrawsTitleBar => false;

    /// <inheritdoc cref="SdlPlatform(Func{string, bool})"/>
    public LinuxPlatform(Func<string, bool> skipOutsideChange) : base(skipOutsideChange)
    {
        // By default, SDL turns Ctrl+C and SIGTERM into an event, which never ends an app that hangs
        SDL_SetHint(SDL_HINT_NO_SIGNAL_HANDLERS, "1"u8);

        // By default, SDL also sends SDL_EVENT_QUIT when the user closes the window, which the app can refuse
        SDL_SetHint(SDL_HINT_QUIT_ON_LAST_WINDOW_CLOSE, "0"u8);
    }

    protected override void WakeMain()
    {
        var e = new SDL_Event { type = (uint)SDL_EventType.SDL_EVENT_USER };
        SDL_PushEvent(&e);
    }

    protected override void WaitWithoutMessages(Task task) => task.Wait();

    public override PlatformWindow CreateMainWindow(string title, Size size, int smallestHeight, bool isAutomated, WindowPlacement? placement)
    {
        var window = CreateHiddenWindow(title);
        var handle = (SDL_Window*)window.Handle;

        MainWindow = window;
        SmallestHeight = smallestHeight;

        // The title bar of the system lies outside of the content
        window.IsFrame = static _ => false;
        window.TitleBarChanged = () => Queue.Post(() => UpdateSmallestSize(window));
        SetIcon(handle);

        if (isAutomated)
        {
            ShowWindowsWithoutFocus();
            placement = null;
        }

        if (placement is { } saved)
        {
            NormalBounds = saved.Bounds;

            if (!IsWayland && IsInReach(saved.Bounds))
            {
                ThrowOnError(SDL_SetWindowPosition(handle, saved.Bounds.X, saved.Bounds.Y));
            }
        }
        else
        {
            NormalBounds.Size = Scale(size, handle);
        }

        ThrowOnError(SDL_SetWindowSize(handle, NormalBounds.Width, NormalBounds.Height));
        SDL_SyncWindow(handle);

        if (placement is { IsMaximized: true })
        {
            MaximizeWhenShown(window);
        }

        HasText = SDL_HasClipboardText();
        UpdateWindow(window);

        // SDL has dropped the events of WakeMain before StartVideo
        Queue.RunPending();
        return window;
    }

    /// <summary>Whether the user can reach the title bar of a window at the saved place. The place is empty after a start on Wayland.</summary>
    private static bool IsInReach(Rectangle bounds) => !bounds.Location.IsEmpty && IsOnDisplay(bounds.X + bounds.Width / 2, bounds.Y);

    private void SetIcon(SDL_Window* window)
    {
        var file = Icon.EncodePng(IconSize);

        fixed (byte* data = file)
        {
            var picture = SDL_LoadPNG_IO(SDL_IOFromConstMem((nint)data, (nuint)file.Length), true);

            // Fails on a Wayland desktop that has no icons for windows
            SDL_SetWindowIcon(window, picture);
            SDL_DestroySurface(picture);
        }
    }

    /// <summary>Converts the size of a window from 100% scale to units of SDL, rounded up.</summary>
    private static Size Scale(SizeF size, SDL_Window* window)
    {
        var scale = SDL_GetWindowDisplayScale(window) / SDL_GetWindowPixelDensity(window);
        return Size.Ceiling(size * scale);
    }

    protected override void OnEvent(SDL_Event e)
    {
        base.OnEvent(e);

        switch (e.Type)
        {
            case SDL_EventType.SDL_EVENT_USER:
                Queue.RunPending();
                break;

            case SDL_EventType.SDL_EVENT_QUIT when !IsQuitting:
                OnDisplayLost(MainWindow!);
                break;

            case SDL_EventType.SDL_EVENT_CLIPBOARD_UPDATE:
                HasText = SDL_HasClipboardText();
                break;

            case SDL_EventType.SDL_EVENT_DROP_BEGIN:
                DroppedPaths.Clear();
                break;

            case SDL_EventType.SDL_EVENT_DROP_FILE:
            case SDL_EventType.SDL_EVENT_DROP_TEXT:
                DroppedPaths.Add(e.drop.GetData()!);
                IsDroppedText = e.Type == SDL_EventType.SDL_EVENT_DROP_TEXT;
                break;

            case SDL_EventType.SDL_EVENT_DROP_COMPLETE:
                MainWindow!.Dropped?.Invoke(new DraggedPaths([.. DroppedPaths], IsDroppedText));
                break;

            case SDL_EventType.SDL_EVENT_DISPLAY_CURRENT_MODE_CHANGED:
                UpdateRefreshInterval(MainWindow!);
                break;

            case SDL_EventType.SDL_EVENT_WINDOW_ENTER_FULLSCREEN:
                IsFullscreenConfirmed = true;
                break;

            case SDL_EventType.SDL_EVENT_WINDOW_SHOWN:
            case SDL_EventType.SDL_EVENT_WINDOW_EXPOSED:
            case SDL_EventType.SDL_EVENT_WINDOW_MOVED:
            case SDL_EventType.SDL_EVENT_WINDOW_RESIZED:
            case SDL_EventType.SDL_EVENT_WINDOW_PIXEL_SIZE_CHANGED:
            case SDL_EventType.SDL_EVENT_WINDOW_MINIMIZED:
            case SDL_EventType.SDL_EVENT_WINDOW_MAXIMIZED:
            case SDL_EventType.SDL_EVENT_WINDOW_RESTORED:
            case SDL_EventType.SDL_EVENT_WINDOW_LEAVE_FULLSCREEN:
            case SDL_EventType.SDL_EVENT_WINDOW_OCCLUDED:
            case SDL_EventType.SDL_EVENT_WINDOW_DISPLAY_CHANGED:
            case SDL_EventType.SDL_EVENT_WINDOW_DISPLAY_SCALE_CHANGED:
                if (FindWindow(e) is { } window && window == MainWindow)
                {
                    if (e.Type == SDL_EventType.SDL_EVENT_WINDOW_LEAVE_FULLSCREEN)
                    {
                        EndFullscreen(window);
                    }

                    UpdateWindow(window);
                }

                break;
        }
    }

    /// <summary>Saves and closes the app after the end of the Wayland compositor. Nobody can answer a question of the app then.</summary>
    private static void OnDisplayLost(PlatformWindow window)
    {
        window.SessionEnding?.Invoke().Wait(SavingTimeout);
        window.SessionEnded?.Invoke();
    }

    /// <summary>Ends fullscreen in the app too after the desktop has ended it.</summary>
    private void EndFullscreen(PlatformWindow window)
    {
        // The event also comes late for a request of the app, which can ask for fullscreen again meanwhile
        if (window.WantsFullscreen && IsFullscreenConfirmed)
        {
            window.WantsFullscreen = false;
            window.FullscreenEnded?.Invoke();
        }
    }

    /// <summary>Reads the state, size and scale of the main window again, and requests a frame.</summary>
    private void UpdateWindow(PlatformWindow window)
    {
        var handle = (SDL_Window*)window.Handle;
        var flags = SDL_GetWindowFlags(handle);
        var isMinimized = (flags & SDL_WindowFlags.SDL_WINDOW_MINIMIZED) != 0;
        var isCovered = (flags & SDL_WindowFlags.SDL_WINDOW_OCCLUDED) != 0;

        // Wayland only tells that a window is covered, and presenting can block until the window shows again
        window.IsMinimized = isMinimized || isCovered;

        // The desktop can enter and leave fullscreen later than the app asks for
        var isFullscreen = window.WantsFullscreen || (flags & SDL_WindowFlags.SDL_WINDOW_FULLSCREEN) != 0;

        // SDL clears the flag of a maximized window that gets minimized
        if (!isMinimized && !isFullscreen)
        {
            window.IsMaximized = (flags & SDL_WindowFlags.SDL_WINDOW_MAXIMIZED) != 0;
        }

        if (!isMinimized && !isFullscreen && !window.IsMaximized)
        {
            UpdateNormalBounds(handle);
        }

        window.PixelDensity = SDL_GetWindowPixelDensity(handle);
        UpdateRefreshInterval(window);
        UpdateSmallestSize(window);
        window.RequestFrame(GetContentSize(window), SDL_GetWindowDisplayScale(handle));
    }

    private void UpdateNormalBounds(SDL_Window* handle)
    {
        int x, y, width, height;
        ThrowOnError(SDL_GetWindowPosition(handle, &x, &y));
        ThrowOnError(SDL_GetWindowSize(handle, &width, &height));

        lock (BoundsLock)
        {
            NormalBounds.Size = new Size(width, height);

            if (!IsWayland)
            {
                NormalBounds.Location = new Point(x, y);
            }
        }
    }

    /// <summary>Limits the size of the main window after a change of the title bar or scale.</summary>
    private void UpdateSmallestSize(PlatformWindow window)
    {
        // Fullscreen leaves out the title bar
        if (window.SmallestWidth == 0)
        {
            return;
        }

        var handle = (SDL_Window*)window.Handle;
        var smallest = Scale(new SizeF(window.SmallestWidth, SmallestHeight), handle);

        // SDL also sets the size of the window in each call
        if (smallest != SmallestSize)
        {
            SmallestSize = smallest;
            ThrowOnError(SDL_SetWindowMinimumSize(handle, smallest.Width, smallest.Height));
        }
    }

    public override WindowPlacement? GetPlacement(PlatformWindow window)
    {
        lock (BoundsLock)
        {
            return new WindowPlacement(NormalBounds, window.IsMaximized);
        }
    }

    public override void SetFullscreen(PlatformWindow window, bool isFullscreen) => Queue.Post(() =>
    {
        var handle = (SDL_Window*)window.Handle;
        window.WantsFullscreen = isFullscreen;
        ThrowOnError(SDL_SetWindowFullscreen(handle, isFullscreen));

        // SDL sends no event when the desktop has changed the window before, or has refused fullscreen
        var hasFlag = (SDL_GetWindowFlags(handle) & SDL_WindowFlags.SDL_WINDOW_FULLSCREEN) != 0;
        IsFullscreenConfirmed = isFullscreen && hasFlag;

        if (!isFullscreen && !hasFlag)
        {
            UpdateWindow(window);
        }
    });

    public override void UpdateFrameTheme(PlatformWindow window)
    {
        // The desktop chooses the colors of the frame
    }

    public override void OpenSystemMenu(PlatformWindow window, Point position) => throw new NotSupportedException();

    public override void RaiseWindow(PlatformWindow window)
    {
        RestoreWindow(window);

        Queue.Post(() =>
        {
            if (!SDL_RaiseWindow((SDL_Window*)window.Handle))
            {
                Log.Warn(nameof(LinuxPlatform), $"Failed to bring the window to the front: {SDL_GetError()}");
            }
        });
    }

    public override void TakeFiles(Action<string[]>? open)
    {
        Listener?.Dispose();
        Listener = null;

        if (open == null)
        {
            return;
        }

        try
        {
            Listener = new FileListener(SocketFolder, () => !IsErrorShown, (token, files) =>
            {
                SetActivationToken(token);
                open(files);
            });
        }
        catch (Exception e) when (e is SocketException or ArgumentException or IOException or UnauthorizedAccessException)
        {
            // A later start opens a window of its own then
            Log.Warn(nameof(LinuxPlatform), $"Failed to listen for files of a later start: {e.Message}");
        }
    }

    /// <summary>Passes the token of a later start to the next <see cref="RaiseWindow"/>.</summary>
    /// <param name="token">Value of <see cref="LinuxSecondStart.ActivationToken"/>, or empty for none.</param>
    private void SetActivationToken(string token)
    {
        if (token.Length > 0)
        {
            // SDL_RaiseWindow reads the variable, which Environment.SetEnvironmentVariable would only change inside of .NET
            Queue.Post(() => SDL_setenv_unsafe(LinuxSecondStart.ActivationToken, token, 1));
        }
    }

    public override void SetTaskbarBadge(PlatformWindow window, TaskbarBadge? badge)
    {
        // TODO: Show the badge on desktops that have one
    }

    // TODO: Pick a color through the portal of the desktop
    public override bool CanPickColor => false;

    protected override Task<Color?> StartPicking(PlatformWindow window, Action<Color> pointed, CancellationToken cancellationToken) => throw new NotSupportedException();

    protected override bool HasSystemClipboardText => HasText;

    protected override string? TrySetClipboardText(string text) => SDL_SetClipboardText(text) ? null : SDL_GetError();

    protected override Func<string?> PrepareClipboardPicture(SKBitmap picture)
    {
        var png = EncodePng(picture);
        return () => TrySetClipboardPng(png);
    }

    /// <summary>Offers a PNG file to other programs for as long as the app runs, or until the next copy.</summary>
    /// <returns>Reason why that failed, or null.</returns>
    /// <remarks>
    /// On X11, SDL sends the file in one request. A file above the limit of the server, often 16 MB, pastes nothing without an error.
    /// </remarks>
    private static string? TrySetClipboardPng(byte[] png)
    {
        // FreeClipboardData frees the handle once another copy replaces this one
        var handle = GCHandle.ToIntPtr(GCHandle.Alloc(png, GCHandleType.Pinned));

        fixed (byte* type = "image/png"u8)
        {
            var types = type;
            var hasSucceeded = SDL_SetClipboardData(&ReadClipboardData, &FreeClipboardData, handle, &types, 1);
            return hasSucceeded ? null : SDL_GetError();
        }
    }

    /// <summary>Gives the pinned data of the handle to SDL.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static nint ReadClipboardData(nint handle, byte* type, nuint* length)
    {
        var data = GCHandle.FromIntPtr(handle);
        *length = (nuint)((byte[])data.Target!).Length;
        return data.AddrOfPinnedObject();
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void FreeClipboardData(nint handle) => GCHandle.FromIntPtr(handle).Free();

    protected override (string Text, string? Error) TryGetClipboardText() => (SDL_GetClipboardText() ?? string.Empty, null);

    protected override void OpenAddress(string url)
    {
        // Unlike xdg-open, SDL also lets the browser come to the front
        var error = Queue.Run(() => SDL_OpenURL(url) ? null : SDL_GetError()).GetAwaiter().GetResult();

        if (error != null)
        {
            throw new Win32Exception(error);
        }
    }

    /// <remarks>Only logs an error of <c>xdg-open</c>, which can run until the opened app closes.</remarks>
    protected override Process? OpenInShell(string target, string verb = "")
    {
        var process = base.OpenInShell(target, verb);

        if (process != null)
        {
            process.Exited += (_, _) =>
            {
                if (process.ExitCode != 0)
                {
                    Log.Error(nameof(LinuxPlatform), $"Failed to open {target}: exit code {process.ExitCode}");
                }

                process.Dispose();
            };
            process.EnableRaisingEvents = true;
        }

        return process;
    }

    protected override void SelectInFileManager(string path)
    {
        if (!TryShowInFileManager(path))
        {
            OpenInShell(Path.GetDirectoryName(path)!);
        }
    }

    /// <summary>Asks the file manager of the desktop to select a file.</summary>
    /// <returns>False without such a file manager, or without <c>dbus-send</c>.</returns>
    private static bool TryShowInFileManager(string path)
    {
        string[] arguments =
        [
            "--session",
            "--print-reply",
            "--dest=org.freedesktop.FileManager1",
            "/org/freedesktop/FileManager1",
            "org.freedesktop.FileManager1.ShowItems",
            $"array:string:{FileUri.FromPath(path)}",
            "string:",
        ];

        try
        {
            return Process.RunAndCaptureText("dbus-send", arguments).ExitStatus.ExitCode == 0;
        }
        catch (Win32Exception)
        {
            return false;
        }
    }

    public override void Dispose()
    {
        Listener?.Dispose();
        base.Dispose();
    }
}
