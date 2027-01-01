using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using SDL;
using SkiaSharp;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Core;
using static SDL.SDL3;

namespace ValveResourceFormat.App.Platform;

/// <summary>SDL event loop, windows, input, pointer, OpenGL contexts and message boxes, and the clipboard. Created, run and disposed by the main thread.</summary>
internal abstract unsafe class SdlPlatform : IPlatform, IDisposable
{
    /// <summary>Maximum length of a skipped copy in the log, in characters.</summary>
    private const int LoggedCharacters = 200;

    /// <summary>Refresh rate in hertz for a display that reports none, or viewers would draw without a limit.</summary>
    private const float UsualRefreshRate = 60;

    /// <summary>Longest wait for an event in <see cref="HandleEventsUntil"/>, in milliseconds.</summary>
    private const int PollInterval = 20;

    /// <summary>Longest wait of the main thread for a frame of a new size, in milliseconds.</summary>
    protected const int FrameTimeout = 50;

    /// <summary>Title of the hidden windows, which only system tools show.</summary>
    private const string ContextWindowTitle = "Source 2 Viewer OpenGL";

    /// <summary>Work posted to the main thread.</summary>
    protected ThreadQueue Queue { get; }

    private bool IsMainThread => SynchronizationContext.Current == Queue;

    private readonly Func<string, bool> SkipOutsideChange;

    // Not a method group in OnEvent, which would create a delegate for each event
    private readonly Func<string> ReadClipboard;

    /// <summary>All windows by <see cref="PlatformWindow.Handle"/>.</summary>
    private readonly Dictionary<nint, PlatformWindow> Windows = [];

    /// <summary>Hidden window whose context never draws. Stays current on the main thread, because SDL shares new contexts with the current one.</summary>
    [SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "Disposed with all other windows")]
    private PlatformWindow? SharedWindow;

    /// <summary>Cursors of the system that were used so far. Freed by <c>SDL_Quit</c>.</summary>
    private readonly Dictionary<PointerShape, nint> Cursors = [];

    /// <summary>Task source that the first error box completes before opening. Replaced when the app goes on after the box.</summary>
    private volatile TaskCompletionSource ErrorShown = CreateTaskSource();

    /// <summary>Whether an error box is open that may end the app.</summary>
    protected bool IsErrorShown => ErrorShown.Task.IsCompleted;

    /// <summary>Whether <see cref="Quit"/> ends the event loop. Main thread only.</summary>
    protected bool IsQuitting { get; private set; }

    /// <summary>Whether the window has held the pointer before, which is logged once.</summary>
    private bool HasHeldPointer;

    private readonly AppClipboard Clipboard;

    /// <summary>Handle of this object for <see cref="OnFilter"/>.</summary>
    private GCHandle Handle;

    /// <summary>Whether an error box is open on the main thread. The loop of the box also runs the queue and window procedures.</summary>
    public static bool IsBoxOnMainThread { get; private set; }

    /// <summary>Last text that was not copied because of <see cref="SkipOutsideChange"/>.</summary>
    public string? SkippedText { get; private set; }

    /// <summary>Whether <see cref="SkipOutsideChange"/> skips every change. Copied text then stays in the app, and sound reaches no device.</summary>
    public bool SkipsOutsideChanges { get; init; }

    public abstract InputSettings InputSettings { get; }

    public bool IsSystemDark
    {
        get => Volatile.Read(ref field);
        private set => Volatile.Write(ref field, value);
    }

    public abstract bool DrawsTitleBar { get; }

    /// <summary>Whether SDL uses Wayland, where no window knows its place on the screen. Main thread only.</summary>
    protected static bool IsWayland => SDL_GetCurrentVideoDriver() == "wayland";

    public abstract void UpdateFrameTheme(PlatformWindow window);

    /// <summary>Creates a platform that can already show and copy errors, such as a failure of <see cref="StartVideo"/>.</summary>
    /// <param name="skipOutsideChange">Callback that returns whether to skip an access outside of the app, given as an imperative phrase.</param>
    protected SdlPlatform(Func<string, bool> skipOutsideChange)
    {
        SkipOutsideChange = skipOutsideChange;
        ReadClipboard = ReadClipboardText;
        Queue = new ThreadQueue(WakeMain);
        Clipboard = new AppClipboard(Queue, TryCopyText, TryReadText);
        SynchronizationContext.SetSynchronizationContext(Queue);
    }

    /// <summary>Initializes the video subsystem of SDL. Call before creating a window.</summary>
    public void StartVideo()
    {
        // By default, SDL keeps the display awake and paints a new window black
        SDL_SetHint(SDL_HINT_VIDEO_ALLOW_SCREENSAVER, "1"u8);
        SDL_SetHint(SDL_HINT_WINDOWS_ERASE_BACKGROUND_MODE, "0"u8);

        // By default, a click that activates the window does nothing else
        SDL_SetHint(SDL_HINT_MOUSE_FOCUS_CLICKTHROUGH, "1"u8);

        // hide_numpad turns the keys of the number pad into digits or arrows, as Num Lock says.
        // The other two options are the default.
        SDL_SetHint(SDL_HINT_KEYCODE_OPTIONS, "french_numbers,hide_numpad,latin_letters"u8);

        // Text fields show the incomplete text, and the system shows the candidates
        SDL_SetHint(SDL_HINT_IME_IMPLEMENTED_UI, "composition"u8);

        ThrowOnError(SDL_Init(SDL_InitFlags.SDL_INIT_VIDEO));

        Handle = GCHandle.Alloc(this);
        SDL_SetEventFilter(&OnFilter, GCHandle.ToIntPtr(Handle));

        // By default, the pointer promises to copy dropped files and text
        SDL_SetEventEnabled((uint)SDL_EventType.SDL_EVENT_DROP_FILE, false);
        SDL_SetEventEnabled((uint)SDL_EventType.SDL_EVENT_DROP_TEXT, false);

        UpdateSystemTheme();
    }

    private void UpdateSystemTheme() => IsSystemDark = SDL_GetSystemTheme() == SDL_SystemTheme.SDL_SYSTEM_THEME_DARK;

    /// <summary>Creates the first OpenGL context, which shares objects with all others.</summary>
    /// <param name="error">Reason why the required OpenGL version is not available.</param>
    public bool TryCreateSharedContext([NotNullWhen(false)] out string? error)
    {
        SetContextAttributes();

        try
        {
            SharedWindow = CreateHiddenWindow(ContextWindowTitle);
        }
        catch (InvalidOperationException e)
        {
            error = e.Message;
            return false;
        }

        // Without a driver, SDL sets an error but still returns the OpenGL 1.1 context of Windows
        error = SDL_GL_GetProcAddress("glSpecializeShader"u8) == 0 ? SDL_GetError() : null;
        return error == null;
    }

    /// <summary>Creates the hidden main window.</summary>
    /// <param name="title">Title of the window and the taskbar button.</param>
    /// <param name="size">Initial size of the window at 100% scale, with the frame on Windows.</param>
    /// <param name="smallestHeight">Smallest height of the window at 100% scale, with the frame on Windows. The smallest width is that of the title bar.</param>
    /// <param name="isAutomated">Whether an agent drives the app. The window then opens without the focus, and not at the saved place.</param>
    /// <param name="placement">Saved place and state of the window, or null to use <paramref name="size"/>.</param>
    public abstract PlatformWindow CreateMainWindow(string title, Size size, int smallestHeight, bool isAutomated, WindowPlacement? placement);

    /// <summary>Adds items at the end of the system menu of the main window, where the system allows that. Main thread only.</summary>
    /// <param name="window">Main window.</param>
    /// <param name="items">Texts of the items, and callbacks that run on the main thread.</param>
    public virtual void AddSystemMenuItems(PlatformWindow window, params (string Text, Action Choose)[] items)
    {
    }

    /// <summary>Makes the main thread run the queue, also inside a modal loop of the system.</summary>
    protected abstract void WakeMain();

    private static void SetContextAttributes()
    {
        ThrowOnError(SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_CONTEXT_MAJOR_VERSION, GLEnvironment.RequiredVersion.Major));
        ThrowOnError(SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_CONTEXT_MINOR_VERSION, GLEnvironment.RequiredVersion.Minor));
        ThrowOnError(SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_CONTEXT_PROFILE_MASK, SDL_GL_CONTEXT_PROFILE_CORE));

        var flags = SDL_GL_CONTEXT_FORWARD_COMPATIBLE_FLAG;
#if DEBUG
        flags |= SDL_GL_CONTEXT_DEBUG_FLAG;
#endif
        ThrowOnError(SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_CONTEXT_FLAGS, flags));
        ThrowOnError(SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_SHARE_WITH_CURRENT_CONTEXT, 1));

        ThrowOnError(SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_RED_SIZE, 8));
        ThrowOnError(SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_GREEN_SIZE, 8));
        ThrowOnError(SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_BLUE_SIZE, 8));
        ThrowOnError(SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_ALPHA_SIZE, 0));
        ThrowOnError(SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_DEPTH_SIZE, 0));
        ThrowOnError(SDL_GL_SetAttribute(SDL_GLAttr.SDL_GL_STENCIL_SIZE, 0));
    }

    /// <summary>Creates a resizable window with an OpenGL context that is not current on any thread.</summary>
    protected PlatformWindow CreateHiddenWindow(string title)
    {
        var properties = SDL_CreateProperties();
        SDL_SetStringProperty(properties, SDL_PROP_WINDOW_CREATE_TITLE_STRING, title);
        SDL_SetBooleanProperty(properties, SDL_PROP_WINDOW_CREATE_HIDDEN_BOOLEAN, true);
        SDL_SetBooleanProperty(properties, SDL_PROP_WINDOW_CREATE_OPENGL_BOOLEAN, true);
        SDL_SetBooleanProperty(properties, SDL_PROP_WINDOW_CREATE_RESIZABLE_BOOLEAN, true);

        // By default, Wayland stretches the window on a scaled display
        SDL_SetBooleanProperty(properties, SDL_PROP_WINDOW_CREATE_HIGH_PIXEL_DENSITY_BOOLEAN, true);

        if (SharedWindow != null)
        {
            // Reuse the pixel format, or SDL searches for one again
            SDL_SetPointerProperty(properties, SDL_PROP_WINDOW_CREATE_WIN32_PIXEL_FORMAT_HWND_POINTER, SharedWindow.SystemHandle);
        }

        var handle = SDL_CreateWindowWithProperties(properties);
        SDL_DestroyProperties(properties);
        ThrowOnError(handle != null);

        SDL_GLContextState* context = null;

        try
        {
            context = SDL_GL_CreateContext(handle);
            ThrowOnError(context != null);

            if (SharedWindow != null)
            {
                MakeCurrent(SharedWindow);
            }
        }
        catch
        {
            SDL_GL_DestroyContext(context);
            SDL_DestroyWindow(handle);
            throw;
        }

        var window = new PlatformWindow((nint)handle, (nint)context)
        {
            SystemHandle = SDL_GetPointerProperty(SDL_GetWindowProperties(handle), SDL_PROP_WINDOW_WIN32_HWND_POINTER, 0),
            FindScreenEdge = IsWayland ? null : point => FindScreenEdge(handle, point),
        };
        Windows.Add(window.Handle, window);
        UpdateRefreshInterval(window);
        return window;
    }

    /// <inheritdoc cref="PlatformWindow.FindScreenEdge"/>
    private static Point FindScreenEdge(SDL_Window* window, Point point)
    {
        int left, top;
        ThrowOnError(SDL_GetWindowPosition(window, &left, &top));
        point.Offset(left, top);

        var edge = Point.Empty;

        if (!IsOnDisplay(point.X - 1, point.Y))
        {
            edge.X = -1;
        }
        else if (!IsOnDisplay(point.X + 1, point.Y))
        {
            edge.X = 1;
        }

        if (!IsOnDisplay(point.X, point.Y - 1))
        {
            edge.Y = -1;
        }
        else if (!IsOnDisplay(point.X, point.Y + 1))
        {
            edge.Y = 1;
        }

        return edge;
    }

    /// <summary>Whether any display shows a pixel.</summary>
    protected static bool IsOnDisplay(int x, int y)
    {
        var point = new SDL_Point { x = x, y = y };
        SDL_Rect bounds;

        // SDL finds the closest display for a point beside all of them
        return SDL_GetDisplayBounds(SDL_GetDisplayForPoint(&point), &bounds) && SDL_PointInRect(&point, &bounds);
    }

    /// <summary>Makes SDL show windows without activating them.</summary>
    protected static void ShowWindowsWithoutFocus() => SDL_SetHint(SDL_HINT_WINDOW_ACTIVATE_WHEN_SHOWN, "0"u8);

    /// <summary>
    /// Blocks the main thread until the task has ended, without handling window messages.
    /// The system can then detect a stuck app and offer to end the process.
    /// </summary>
    protected abstract void WaitWithoutMessages(Task task);

    /// <summary>Handles the events of all windows, until <see cref="Quit"/>.</summary>
    public void RunLoop()
    {
        while (!IsQuitting)
        {
            SDL_Event e;
            ThrowOnError(SDL_WaitEvent(&e));
            OnEvent(e);
        }

        // The app can close between two attempts of a copy
        Clipboard.Finish();
    }

    /// <summary>Called by SDL for each new event, on the thread that adds the event to the queue.</summary>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static SDLBool OnFilter(nint handle, SDL_Event* e)
    {
        var platform = (SdlPlatform)GCHandle.FromIntPtr(handle).Target!;
        return !platform.TryHandleFocus(*e);
    }

    /// <summary>
    /// Handles a change of the focus at once, because <see cref="RunLoop"/> gets no event during a modal loop of the system.
    /// Handles the waiting events of mouse and keyboard first. Otherwise a key pressed before the change would stay held.
    /// </summary>
    /// <returns>Whether the event is handled, and must not reach the queue.</returns>
    private bool TryHandleFocus(SDL_Event e)
    {
        var isFocusChange = e.Type is SDL_EventType.SDL_EVENT_WINDOW_FOCUS_GAINED or SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST;

        if (!isFocusChange || !IsMainThread)
        {
            return false;
        }

        HandleWaitingInput();

        if (e.Type == SDL_EventType.SDL_EVENT_WINDOW_FOCUS_LOST && FindWindow(e) is { } window)
        {
            // SDL would show the pointer somewhere else, and hide it again when the focus comes back
            EndHold(window);
        }

        OnEvent(e);
        return true;
    }

    /// <summary>Tells a window that a modal loop of the system begins. A key pressed before the loop would stay held.</summary>
    protected void OnModalLoop(PlatformWindow window)
    {
        HandleWaitingInput();
        window.AddInput(new InputEvent { Kind = InputKind.ReleasesLost });
    }

    /// <summary>Handles the events of mouse and keyboard that wait in the queue of SDL.</summary>
    private void HandleWaitingInput()
    {
        SDL_Event waiting;

        while (SDL_PeepEvents(&waiting, 1, SDL_EventAction.SDL_GETEVENT, (uint)SDL_EventType.SDL_EVENT_KEY_DOWN, (uint)SDL_EventType.SDL_EVENT_MOUSE_WHEEL) > 0)
        {
            OnEvent(waiting);
        }
    }

    protected virtual void OnEvent(SDL_Event e)
    {
        switch (e.Type)
        {
            case SDL_EventType.SDL_EVENT_WINDOW_CLOSE_REQUESTED:
                var begun = FindWindow(e)?.CloseRequested?.Invoke() ?? Task.CompletedTask;

                // Stop waiting for an error box, which needs the main thread to copy the report
                WaitWithoutMessages(Task.WhenAny(begun, ErrorShown.Task));
                break;

            case SDL_EventType.SDL_EVENT_SYSTEM_THEME_CHANGED:
                UpdateSystemTheme();
                break;

            default:
                if (FindWindow(e) is { } window)
                {
                    SdlInput.Send(e, SDL_GetModState(), window, ReadClipboard);
                }

                break;
        }
    }

    /// <summary>Asks the UI thread whether the session may end. Handles events meanwhile, so that the user can answer a question.</summary>
    protected bool ConfirmSessionEnd(PlatformWindow window)
    {
        SDL_Event e;

        // The system sends this message ahead of the input that waits in the queue
        while (SDL_PollEvent(&e))
        {
            OnEvent(e);
        }

        var answer = window.SessionEnding?.Invoke() ?? Task.FromResult(true);

        // Don't hold up the session for an error box
        HandleEventsUntil(Task.WhenAny(answer, ErrorShown.Task));

        var isRefused = answer.IsCompletedSuccessfully && !answer.Result;
        return !isRefused;
    }

    /// <summary>Closes the app when the session ends, and waits until the UI thread has ended. The system may end the process right after.</summary>
    protected void EndSession(PlatformWindow window)
    {
        window.SessionEnded?.Invoke();
        HandleEventsUntil(ErrorShown.Task);
    }

    /// <summary>Handles events until a task has ended or the UI thread calls <see cref="Quit"/>, inside of a window message.</summary>
    private void HandleEventsUntil(Task task)
    {
        while (!task.IsCompleted && !IsQuitting)
        {
            SDL_Event e;

            // Poll the task, because its end does not wake SDL_WaitEventTimeout
            if (SDL_WaitEventTimeout(&e, PollInterval))
            {
                OnEvent(e);
            }
        }

        if (IsQuitting)
        {
            // This loop may have taken the event that ends RunLoop
            PushQuitEvent();
        }
    }

    /// <summary>Finds the window of an event, or returns null for a destroyed window.</summary>
    protected PlatformWindow? FindWindow(SDL_Event e) => Windows.GetValueOrDefault((nint)SDL_GetWindowFromEvent(&e));

    /// <summary>Reads the refresh rate of the display that the window is on. Main thread only.</summary>
    internal static void UpdateRefreshInterval(PlatformWindow window)
    {
        var mode = SDL_GetCurrentDisplayMode(SDL_GetDisplayForWindow((SDL_Window*)window.Handle));

        // Windows reports 0 or 1 for the default rate of a display, such as one of a remote desktop
        var isKnown = mode != null && mode->refresh_rate > 1;
        var rate = isKnown ? mode->refresh_rate : UsualRefreshRate;
        window.RefreshInterval = TimeSpan.FromSeconds(1 / rate);
    }

    public virtual void ShowWindow(PlatformWindow window) => Queue.Post(() => ThrowOnError(SDL_ShowWindow((SDL_Window*)window.Handle)));

    /// <summary>Makes <see cref="ShowWindow"/> maximize a hidden window. Main thread only.</summary>
    protected static void MaximizeWhenShown(PlatformWindow window) => ThrowOnError(SDL_MaximizeWindow((SDL_Window*)window.Handle));

    public void HideWindow(PlatformWindow window) => Queue.Post(() => ThrowOnError(SDL_HideWindow((SDL_Window*)window.Handle)));

    public virtual void RestoreWindow(PlatformWindow window) => Queue.Post(() =>
    {
        var handle = (SDL_Window*)window.Handle;

        // SDL would also restore a maximized window to the usual size. IsMinimized can stand for a covered one.
        if ((SDL_GetWindowFlags(handle) & SDL_WindowFlags.SDL_WINDOW_MINIMIZED) != 0)
        {
            ThrowOnError(SDL_RestoreWindow(handle));
        }
    });

    public abstract void SetFullscreen(PlatformWindow window, bool isFullscreen);

    public abstract void RaiseWindow(PlatformWindow window);

    public abstract void TakeFiles(Action<string[]>? open);

    public abstract void SetTaskbarBadge(PlatformWindow window, TaskbarBadge? badge);

    public abstract WindowPlacement? GetPlacement(PlatformWindow window);

    public void SetWindowTitle(PlatformWindow window, string title) => Queue.Post(() => ThrowOnError(SDL_SetWindowTitle((SDL_Window*)window.Handle, title)));

    public Task<PlatformWindow> CreateContextWindow() => Queue.Run(() => CreateHiddenWindow(ContextWindowTitle));

    public void DestroyWindow(PlatformWindow window) => Queue.Post(() =>
    {
        Windows.Remove(window.Handle);
        Destroy(window);
    });

    private static void Destroy(PlatformWindow window)
    {
        SDL_GL_DestroyContext((SDL_GLContextState*)window.Context);
        SDL_DestroyWindow((SDL_Window*)window.Handle);
        window.Dispose();
    }

    public void Quit() => Queue.Post(() =>
    {
        IsQuitting = true;
        PushQuitEvent();
    });

    /// <summary>Ends <c>SDL_WaitEvent</c> in <see cref="RunLoop"/>.</summary>
    private static void PushQuitEvent()
    {
        var e = new SDL_Event { type = (uint)SDL_EventType.SDL_EVENT_QUIT };
        ThrowOnError(SDL_PushEvent(&e));
    }

    public void MakeCurrent(PlatformWindow window)
    {
        ThrowOnError(SDL_GL_MakeCurrent((SDL_Window*)window.Handle, (SDL_GLContextState*)window.Context));

        // Fails on X11 when the driver can't change the interval
        SDL_GL_SetSwapInterval(0);
    }

    public void ReleaseContext() => ThrowOnError(SDL_GL_MakeCurrent(null, null));

    public nint GetGLFunction(string name) => SDL_GL_GetProcAddress(name);

    /// <summary>Gets the size of the content in pixels, which can be newer than <see cref="PlatformWindow.Size"/>. Any thread.</summary>
    protected static Size GetContentSize(PlatformWindow window)
    {
        int width, height;
        ThrowOnError(SDL_GetWindowSizeInPixels((SDL_Window*)window.Handle, &width, &height));
        return new Size(width, height);
    }

    /// <summary>Reads the size of the content again and requests a frame, unless the window is minimized. Main thread only.</summary>
    private static void UpdateSize(PlatformWindow window)
    {
        if (!window.IsMinimized)
        {
            window.RequestFrame(GetContentSize(window), window.Scale);
        }
    }

    public bool SwapBuffers(PlatformWindow window, Size frameSize)
    {
        if (GetContentSize(window) == frameSize)
        {
            window.OutdatedSince = null;
        }
        else
        {
            // Two nested size messages can leave an outdated size in the window
            Queue.Post(resized => UpdateSize((PlatformWindow)resized!), window);

            window.OutdatedSince ??= Stopwatch.GetTimestamp();

            // OpenGL aligns the frame with the lower edge of the resized window.
            // Show it anyway if frames take longer than the main thread waits, or a drag would show none.
            if (Stopwatch.GetElapsedTime(window.OutdatedSince.Value).TotalMilliseconds <= FrameTimeout)
            {
                return false;
            }
        }

        ThrowOnError(SDL_GL_SwapWindow((SDL_Window*)window.Handle));
        return true;
    }

    public void SetPointerShape(PointerShape shape) => Queue.Post(() => ThrowOnError(SDL_SetCursor(GetCursor(shape))));

    private SDL_Cursor* GetCursor(PointerShape shape)
    {
        if (Cursors.TryGetValue(shape, out var existing))
        {
            return (SDL_Cursor*)existing;
        }

        var kind = shape switch
        {
            PointerShape.Hand => SDL_SystemCursor.SDL_SYSTEM_CURSOR_POINTER,
            PointerShape.Text => SDL_SystemCursor.SDL_SYSTEM_CURSOR_TEXT,
            PointerShape.Cross => SDL_SystemCursor.SDL_SYSTEM_CURSOR_CROSSHAIR,
            PointerShape.ResizeHorizontal => SDL_SystemCursor.SDL_SYSTEM_CURSOR_EW_RESIZE,
            PointerShape.ResizeVertical => SDL_SystemCursor.SDL_SYSTEM_CURSOR_NS_RESIZE,
            PointerShape.Wait => SDL_SystemCursor.SDL_SYSTEM_CURSOR_WAIT,
            _ => SDL_SystemCursor.SDL_SYSTEM_CURSOR_DEFAULT,
        };

        var cursor = SDL_CreateSystemCursor(kind);
        ThrowOnError(cursor != null);
        Cursors.Add(shape, (nint)cursor);
        return cursor;
    }

    public void HoldPointer(PlatformWindow window, Point? place) => Queue.Post(() =>
    {
        // SDL drops the moves that wait when the mode changes
        HandleWaitingInput();

        if (place is { } start)
        {
            BeginHold(window, start);
        }
        else
        {
            EndHold(window);
        }
    });

    /// <summary>Hides and holds the pointer, unless the window has lost the focus since the call was posted.</summary>
    private void BeginHold(PlatformWindow window, Point place)
    {
        var handle = (SDL_Window*)window.Handle;

        if (SDL_GetKeyboardFocus() != handle || SkipOutsideChange("hide and hold the pointer"))
        {
            return;
        }

        ThrowOnError(SDL_SetWindowRelativeMouseMode(handle, true));
        window.HeldPointer = place;
        SendMissedReleases(handle);

        if (!HasHeldPointer)
        {
            HasHeldPointer = true;
            Log.Debug(nameof(SdlPlatform), "Raw mouse input enabled");
        }
    }

    /// <summary>Sends the releases that SDL missed while the mode changed.</summary>
    private void SendMissedReleases(SDL_Window* handle)
    {
        var missed = SDL_GetMouseState(null, null) & ~SDL_GetGlobalMouseState(null, null);

        if ((missed & SDL_MouseButtonFlags.SDL_BUTTON_LMASK) != 0)
        {
            SendRelease(handle, SDLButton.SDL_BUTTON_LEFT);
        }

        if ((missed & SDL_MouseButtonFlags.SDL_BUTTON_RMASK) != 0)
        {
            SendRelease(handle, SDLButton.SDL_BUTTON_RIGHT);
        }
    }

    private void SendRelease(SDL_Window* handle, SDLButton button)
    {
        var e = new SDL_Event { type = (uint)SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP };
        e.common.timestamp = SDL_GetTicksNS();
        e.button.windowID = SDL_GetWindowID(handle);
        e.button.button = (byte)button;
        OnEvent(e);
    }

    /// <summary>Shows the pointer again at <see cref="PlatformWindow.HeldPointer"/>, or does nothing when the window doesn't hold the pointer.</summary>
    private static void EndHold(PlatformWindow window)
    {
        if (window.HeldPointer is not { } place)
        {
            return;
        }

        var handle = (SDL_Window*)window.Handle;
        window.HeldPointer = null;

        // Only noted while the pointer is hidden. SDL moves the pointer there when the mode ends.
        SDL_WarpMouseInWindow(handle, place.X / window.PixelDensity, place.Y / window.PixelDensity);
        ThrowOnError(SDL_SetWindowRelativeMouseMode(handle, false));
    }

    public abstract bool CanPickColor { get; }

    public Task<Color?> PickColor(PlatformWindow window, Action<Color> pointed, CancellationToken cancellationToken)
    {
        if (SkipOutsideChange("pick a color from the screen"))
        {
            return Task.FromResult<Color?>(null);
        }

        return Queue.Run(() => StartPicking(window, pointed, cancellationToken), cancellationToken).Unwrap();
    }

    /// <summary>Begins <see cref="PickColor"/>. Main thread only.</summary>
    /// <inheritdoc cref="PickColor"/>
    protected abstract Task<Color?> StartPicking(PlatformWindow window, Action<Color> pointed, CancellationToken cancellationToken);

    public void SetTextInput(PlatformWindow window, Rectangle? caret) => Queue.Post(() =>
    {
        var handle = (SDL_Window*)window.Handle;

        if (caret is not { } place)
        {
            ThrowOnError(SDL_StopTextInput(handle));
            return;
        }

        var density = window.PixelDensity;
        var area = new SDL_Rect
        {
            x = (int)(place.X / density),
            y = (int)(place.Y / density),
            w = (int)(place.Width / density),
            h = (int)(place.Height / density),
        };
        ThrowOnError(SDL_SetTextInputArea(handle, &area, 0));

        if (!SDL_TextInputActive(handle))
        {
            ThrowOnError(SDL_StartTextInput(handle));
        }
    });

    public void ClearComposition(PlatformWindow window) => Queue.Post(() => ThrowOnError(SDL_ClearComposition((SDL_Window*)window.Handle)));

    public Task SetClipboardText(string text)
    {
        if (!IsMainThread)
        {
            return Clipboard.SetText(text);
        }

        // The main thread can't wait for its own queue
        return Clipboard.SetTextNow(text);
    }

    /// <summary>Copies the text, unless <see cref="SkipOutsideChange"/> skips the change.</summary>
    /// <returns>Reason why the copy failed, or null.</returns>
    private string? TryCopyText(string text)
    {
        var start = text[..Math.Min(text.Length, LoggedCharacters)];

        if (SkipOutsideChange(string.Create(CultureInfo.InvariantCulture, $"copy {text.Length} characters of text: {start}")))
        {
            SkippedText = text;
            return null;
        }

        return TrySetClipboardText(text);
    }

    public Task SetClipboardPicture(Func<Task<SKBitmap>> readPicture) => Clipboard.SetPicture(readPicture, PreparePicture);

    /// <summary>Encodes a picture as <see cref="PrepareClipboardPicture"/>, for a copy that <see cref="SkipOutsideChange"/> can skip.</summary>
    private Func<string?> PreparePicture(SKBitmap picture)
    {
        var tryCopy = PrepareClipboardPicture(picture);
        var size = string.Create(CultureInfo.InvariantCulture, $"{picture.Width}x{picture.Height}");

        return () =>
        {
            if (SkipOutsideChange($"copy an image of {size}"))
            {
                // The clipboard has no text then
                SkippedText = null;
                return null;
            }

            return tryCopy();
        };
    }

    /// <summary>Reads the text of the clipboard once, which is empty after an error.</summary>
    private string ReadClipboardText() => TryReadText().Text;

    public Task<string> GetClipboardText() => Clipboard.GetText();

    /// <summary>Reads the text of the clipboard once, or <see cref="SkippedText"/> when <see cref="SkipOutsideChange"/> skips that.</summary>
    /// <returns>Text, which is empty without one, and the reason why reading failed, or null.</returns>
    private (string Text, string? Error) TryReadText()
        => SkipOutsideChange("read the text of the clipboard") ? (SkippedText ?? string.Empty, null) : TryGetClipboardText();

    public bool HasClipboardText => SkipsOutsideChanges ? SkippedText != null : HasSystemClipboardText;

    /// <summary>Whether the system clipboard has a text. Any thread.</summary>
    protected abstract bool HasSystemClipboardText { get; }

    public void PasteText(PlatformWindow window, InputEvent paste)
        => Queue.Post(() => window.AddInput(paste with { Text = ReadClipboardText() }));

    /// <summary>Copies the text to the system clipboard. The text must stay there when the app ends.</summary>
    /// <returns>Reason why the copy failed, or null.</returns>
    protected abstract string? TrySetClipboardText(string text);

    /// <summary>Encodes a picture for other programs on the calling thread.</summary>
    /// <returns>Callback for the main thread that tries the copy to the system clipboard once. Returns the reason why that failed, or null.</returns>
    protected abstract Func<string?> PrepareClipboardPicture(SKBitmap picture);

    /// <summary>Encodes a picture as a PNG with little compression, because the user waits for the copy.</summary>
    protected static byte[] EncodePng(SKBitmap picture)
    {
        using var pixels = picture.PeekPixels();
        using var png = pixels.Encode(new SKPngEncoderOptions(SKPngEncoderFilterFlags.Sub, zLibLevel: 1));
        return png?.ToArray() ?? throw new InvalidOperationException("Failed to encode the picture");
    }

    /// <summary>Reads the text of the system clipboard.</summary>
    /// <returns>Text, which is empty without one, and the reason why reading failed, or null.</returns>
    protected abstract (string Text, string? Error) TryGetClipboardText();

    public Task<IReadOnlyList<string>> OpenFiles(PlatformWindow window, string? title, IReadOnlyList<FileType> types, string folder, bool allowsMany)
    {
        var dialog = new FileDialog();
        Queue.Post(() => dialog.OpenFiles(window, title, types, folder, allowsMany));
        return dialog.Paths;
    }

    public Task<IReadOnlyList<string>> OpenFolder(PlatformWindow window, string? title, string folder, bool allowsMany)
    {
        var dialog = new FileDialog();
        Queue.Post(() => dialog.OpenFolder(window, title, folder, allowsMany));
        return dialog.Paths;
    }

    public Task<ChosenFile?> SaveFile(PlatformWindow window, string title, string name, IReadOnlyList<FileType> types, string folder)
    {
        var dialog = new FileDialog();
        Queue.Post(() => dialog.SaveFile(window, title, name, types, folder));
        return dialog.WaitForFileAsync();
    }

    public abstract void OpenSystemMenu(PlatformWindow window, Point position);

    public void OpenUrl(string url)
    {
        if (SkipOutsideChange($"open {url}"))
        {
            return;
        }

        OpenAddress(url);
    }

    /// <summary>Opens an address in the default browser. Any thread except the main thread.</summary>
    /// <exception cref="System.ComponentModel.Win32Exception">The system can't open the address.</exception>
    protected virtual void OpenAddress(string url) => OpenInShell(url);

    public void OpenWithDefaultApp(string path)
    {
        if (SkipOutsideChange($"open {path} with the default app"))
        {
            return;
        }

        OpenInShell(path);
    }

    /// <summary>Opens a file, folder or address in the default app of the system.</summary>
    /// <param name="target">Path or address.</param>
    /// <param name="verb">Action of Windows, or empty for the default one.</param>
    /// <returns>Started process, or null when a running app opens the target.</returns>
    protected virtual Process? OpenInShell(string target, string verb = "") => Process.Start(new ProcessStartInfo(target)
    {
        UseShellExecute = true,
        Verb = verb,
    });

    public void RevealFile(string path)
    {
        // File Explorer takes no forward slashes, and a file:// address needs the full path
        path = Path.GetFullPath(path);

        if (!Path.Exists(path) || SkipOutsideChange($"reveal {path} in File Explorer"))
        {
            return;
        }

        if (File.Exists(path))
        {
            SelectInFileManager(path);
            return;
        }

        // The separator at the end keeps Windows from running a program with the name of the folder
        var folder = Path.TrimEndingDirectorySeparator(path) + Path.DirectorySeparatorChar;
        OpenInShell(folder, verb: "open");
    }

    /// <summary>Opens the folder of a file with the file selected.</summary>
    /// <param name="path">Full path of a file that exists.</param>
    protected abstract void SelectInFileManager(string path);

    public int ShowErrorBox(string title, string text, bool goesOn, params ReadOnlySpan<string> buttons)
    {
        ErrorShown.TrySetResult();

        // Clear SDL_VIDEO_DRIVER, or SDL asks only the named driver for a box, even when that driver failed
        SDL_SetHintWithPriority(SDL_HINT_VIDEO_DRIVER, ""u8, SDL_HintPriority.SDL_HINT_OVERRIDE);

        var buttonData = stackalloc SDL_MessageBoxButtonData[buttons.Length];

        for (var i = 0; i < buttons.Length; i++)
        {
            buttonData[i].buttonID = i;
            buttonData[i].text = (byte*)Marshal.StringToCoTaskMemUTF8(buttons[i]);
        }

        buttonData[buttons.Length - 1].flags = SDL_MessageBoxButtonFlags.SDL_MESSAGEBOX_BUTTON_RETURNKEY_DEFAULT | SDL_MessageBoxButtonFlags.SDL_MESSAGEBOX_BUTTON_ESCAPEKEY_DEFAULT;

        var box = new SDL_MessageBoxData
        {
            flags = SDL_MessageBoxFlags.SDL_MESSAGEBOX_ERROR | SDL_MessageBoxFlags.SDL_MESSAGEBOX_BUTTONS_LEFT_TO_RIGHT,
            title = (byte*)Marshal.StringToCoTaskMemUTF8(title),
            message = (byte*)Marshal.StringToCoTaskMemUTF8(text),
            numbuttons = buttons.Length,
            buttons = buttonData,
        };

        if (IsMainThread)
        {
            IsBoxOnMainThread = true;
        }

        var pressed = -1;

        if (!SDL_ShowMessageBox(&box, &pressed))
        {
            Log.Error(nameof(SdlPlatform), $"Failed to show a box: {SDL_GetError()}");
        }

        if (IsMainThread)
        {
            IsBoxOnMainThread = false;
        }

        Marshal.FreeCoTaskMem((nint)box.title);
        Marshal.FreeCoTaskMem((nint)box.message);

        for (var i = 0; i < buttons.Length; i++)
        {
            Marshal.FreeCoTaskMem((nint)buttonData[i].text);
        }

        if (goesOn)
        {
            ErrorShown = CreateTaskSource();
        }

        return pressed;
    }

    private static TaskCompletionSource CreateTaskSource() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    public virtual TimeSpan? FindRefresh(PlatformWindow window, TimeSpan time) => null;

    public void Delay(TimeSpan time) => SDL_DelayPrecise((ulong)time.TotalNanoseconds);

    public IAudioOutput OpenAudio(int sampleRate, int channels)
    {
        // Only the main thread may initialize a subsystem
        var error = Queue.Run(StartAudio).GetAwaiter().GetResult();
        return new SdlAudioOutput(sampleRate, channels, error);
    }

    /// <summary>Initializes the audio subsystem of SDL, unless that has happened already.</summary>
    /// <returns>Error of SDL, or null after a success.</returns>
    private string? StartAudio()
    {
        if (SDL_WasInit(SDL_InitFlags.SDL_INIT_AUDIO) != 0)
        {
            return null;
        }

        if (SkipsOutsideChanges)
        {
            // The highest priority, because an environment variable could choose another driver
            SDL_SetHintWithPriority(SDL_HINT_AUDIO_DRIVER, "dummy"u8, SDL_HintPriority.SDL_HINT_OVERRIDE);
        }

        return SDL_InitSubSystem(SDL_InitFlags.SDL_INIT_AUDIO) ? null : SDL_GetError();
    }

    protected static void ThrowOnError(bool succeeded)
    {
        if (!succeeded)
        {
            throw new InvalidOperationException(SDL_GetError());
        }
    }

    /// <summary>Destroys all windows. No OpenGL context may be current on another thread.</summary>
    public virtual void Dispose()
    {
        Queue.Close();

        // Without StartVideo, only an error box was shown
        if (!Handle.IsAllocated)
        {
            return;
        }

        SDL_SetEventFilter(null, 0);
        ReleaseContext();

        foreach (var window in Windows.Values)
        {
            Destroy(window);
        }

        SDL_Quit();
        Handle.Free();
    }
}
