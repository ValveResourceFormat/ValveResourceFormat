using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using SDL;
using Source2Viewer.UI.Base;
using ValveResourceFormat.Renderer;
using static SDL.SDL3;

namespace Source2Viewer.Platform;

/// <summary>Event loop, windows, OpenGL contexts and message boxes of SDL, and the clipboard. Made, run and disposed by the main thread.</summary>
internal abstract unsafe class SdlPlatform : IPlatform, IDisposable
{
    /// <summary>How much of a skipped copy the log shows, in characters.</summary>
    private const int LoggedCharacters = 200;

    /// <summary>Hertz of a display that doesn't say it. Viewers would draw without a limit otherwise.</summary>
    private const float UsualRefreshRate = 60;

    /// <summary>Work for the main thread.</summary>
    protected ThreadQueue Queue { get; }

    private bool IsMainThread => SynchronizationContext.Current == Queue;

    /// <summary>Method that leaves out a change outside of the app, given as an imperative phrase, and returns whether it did.</summary>
    private readonly Func<string, bool> SkipOutsideChange;

    private readonly Dictionary<SDL_WindowID, PlatformWindow> Windows = [];

    /// <summary>Hidden window whose context never draws. The main thread keeps it current, because SDL shares new contexts with that one.</summary>
    [SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "Disposed with all other windows")]
    private PlatformWindow? SharedWindow;

    /// <summary>Task that ends with the first error that ends the app.</summary>
    private readonly TaskCompletionSource ErrorShown = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private bool IsQuitting;

    private readonly AppClipboard Clipboard;

    /// <summary>Whether an error box is open on the main thread. Its loop also runs the queue and the window procedures.</summary>
    public static bool IsBoxOnMainThread { get; private set; }

    /// <summary>The last text that was copied while changes outside of the app are left out.</summary>
    public string? CopiedText { get; private set; }

    /// <summary>Makes a platform that can show and copy errors from now on, also one of <see cref="StartVideo"/>.</summary>
    /// <param name="skipOutsideChange">Method that leaves out a change outside of the app, given as an imperative phrase, and returns whether it did.</param>
    protected SdlPlatform(Func<string, bool> skipOutsideChange)
    {
        SkipOutsideChange = skipOutsideChange;
        Queue = new ThreadQueue(WakeMain);
        Clipboard = new AppClipboard(Queue, TryCopyText);
        SynchronizationContext.SetSynchronizationContext(Queue);
    }

    /// <summary>Starts the video part of SDL, which everything that shows a window needs first.</summary>
    public static void StartVideo()
    {
        // SDL is made for games. It keeps the display awake, and it paints a new window black
        SDL_SetHint(SDL_HINT_VIDEO_ALLOW_SCREENSAVER, "1"u8);
        SDL_SetHint(SDL_HINT_WINDOWS_ERASE_BACKGROUND_MODE, "0"u8);

        ThrowOnError(SDL_Init(SDL_InitFlags.SDL_INIT_VIDEO));
    }

    /// <summary>Makes the first OpenGL context, which all others share with.</summary>
    /// <param name="error">Reason why there is no context of the required version.</param>
    public bool TryCreateSharedContext([NotNullWhen(false)] out string? error)
    {
        SetContextAttributes();

        try
        {
            SharedWindow = CreateHiddenWindow("Source 2 Viewer OpenGL");
        }
        catch (InvalidOperationException e)
        {
            error = e.Message;
            return false;
        }

        // Without a driver, Windows has only OpenGL 1.1, and SDL returns a context of it although it sets an error
        error = SDL_GL_GetProcAddress("glSpecializeShader"u8) == 0 ? SDL_GetError() : null;
        return error == null;
    }

    /// <summary>Makes the main thread run its queue, also while the system holds it in a loop of its own.</summary>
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

    /// <summary>Makes a window that can be resized, and an OpenGL context for it that no thread has current.</summary>
    protected PlatformWindow CreateHiddenWindow(string title)
    {
        var properties = SDL_CreateProperties();
        SDL_SetStringProperty(properties, SDL_PROP_WINDOW_CREATE_TITLE_STRING, title);
        SDL_SetBooleanProperty(properties, SDL_PROP_WINDOW_CREATE_HIDDEN_BOOLEAN, true);
        SDL_SetBooleanProperty(properties, SDL_PROP_WINDOW_CREATE_OPENGL_BOOLEAN, true);
        SDL_SetBooleanProperty(properties, SDL_PROP_WINDOW_CREATE_RESIZABLE_BOOLEAN, true);

        if (SharedWindow != null)
        {
            // Without this, SDL searches for the pixel format anew
            SDL_SetPointerProperty(properties, SDL_PROP_WINDOW_CREATE_WIN32_PIXEL_FORMAT_HWND_POINTER, GetSystemHandle(SharedWindow));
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

        var window = new PlatformWindow((nint)handle, (nint)context);
        Windows.Add(SDL_GetWindowID(handle), window);
        UpdateRefreshInterval(window);
        return window;
    }

    /// <summary>Makes windows that show from now on leave the focus where it is.</summary>
    protected static void ShowWindowsWithoutFocus() => SDL_SetHint(SDL_HINT_WINDOW_ACTIVATE_WHEN_SHOWN, "0"u8);

    /// <summary>The window handle of Windows, or 0 on other systems.</summary>
    protected static nint GetSystemHandle(PlatformWindow window)
        => SDL_GetPointerProperty(SDL_GetWindowProperties((SDL_Window*)window.Handle), SDL_PROP_WINDOW_WIN32_HWND_POINTER, 0);

    /// <summary>
    /// Holds the main thread until the task has ended. The system then offers to end the app when that takes long,
    /// because its windows don't respond.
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

        // The app can close between two tries
        Clipboard.Finish();
    }

    private void OnEvent(SDL_Event e)
    {
        switch (e.Type)
        {
            case SDL_EventType.SDL_EVENT_WINDOW_CLOSE_REQUESTED:
                var begun = FindWindow(e)?.CloseRequested?.Invoke() ?? Task.CompletedTask;

                // The box of an error needs this thread to copy the report
                WaitWithoutMessages(Task.WhenAny(begun, ErrorShown.Task));
                break;

            case SDL_EventType.SDL_EVENT_WINDOW_EXPOSED:
                FindWindow(e)?.FrameNeeded?.Invoke();
                break;

            case SDL_EventType.SDL_EVENT_WINDOW_DISPLAY_CHANGED:
                if (FindWindow(e) is { } moved)
                {
                    UpdateRefreshInterval(moved);
                }

                break;

            case SDL_EventType.SDL_EVENT_DISPLAY_CURRENT_MODE_CHANGED:
                foreach (var window in Windows.Values)
                {
                    UpdateRefreshInterval(window);
                }

                break;
        }
    }

    /// <summary>The window of a window event, or null when it was destroyed after that.</summary>
    private PlatformWindow? FindWindow(SDL_Event e) => Windows.GetValueOrDefault(e.window.windowID);

    private static void UpdateRefreshInterval(PlatformWindow window)
    {
        var mode = SDL_GetCurrentDisplayMode(SDL_GetDisplayForWindow((SDL_Window*)window.Handle));

        // Some displays don't say it, such as one of a remote desktop
        var isKnown = mode != null && mode->refresh_rate > 0;
        var rate = isKnown ? mode->refresh_rate : UsualRefreshRate;
        window.RefreshInterval = TimeSpan.FromSeconds(1 / rate);
    }

    public void ShowWindow(PlatformWindow window) => Queue.Post(_ => ThrowOnError(SDL_ShowWindow((SDL_Window*)window.Handle)), null);

    public void HideWindow(PlatformWindow window) => Queue.Post(_ => ThrowOnError(SDL_HideWindow((SDL_Window*)window.Handle)), null);

    public Task<PlatformWindow> CreateContextWindow(string title) => Queue.Run(() => CreateHiddenWindow(title));

    public void DestroyWindow(PlatformWindow window) => Queue.Post(_ =>
    {
        Windows.Remove(SDL_GetWindowID((SDL_Window*)window.Handle));
        Destroy(window);
    }, null);

    private static void Destroy(PlatformWindow window)
    {
        SDL_GL_DestroyContext((SDL_GLContextState*)window.Context);
        SDL_DestroyWindow((SDL_Window*)window.Handle);
        window.Dispose();
    }

    public void Quit() => Queue.Post(_ =>
    {
        IsQuitting = true;

        // Ends SDL_WaitEvent
        var e = new SDL_Event { type = (uint)SDL_EventType.SDL_EVENT_QUIT };
        ThrowOnError(SDL_PushEvent(&e));
    }, null);

    public void MakeCurrent(PlatformWindow window)
    {
        ThrowOnError(SDL_GL_MakeCurrent((SDL_Window*)window.Handle, (SDL_GLContextState*)window.Context));
        ThrowOnError(SDL_GL_SetSwapInterval(0));
    }

    public void ReleaseContext() => ThrowOnError(SDL_GL_MakeCurrent(null, null));

    public nint GetGLFunction(string name) => SDL_GL_GetProcAddress(name);

    public void SwapBuffers(PlatformWindow window) => ThrowOnError(SDL_GL_SwapWindow((SDL_Window*)window.Handle));

    public Task SetClipboardText(string text)
    {
        if (!IsMainThread)
        {
            return Clipboard.SetText(text);
        }

        // The main thread can't wait for its own queue
        Clipboard.SetTextNow(text);
        return Task.CompletedTask;
    }

    /// <summary>Copies the text, or leaves that out.</summary>
    /// <returns>Reason why the copy failed, or null.</returns>
    private string? TryCopyText(string text)
    {
        var start = text[..Math.Min(text.Length, LoggedCharacters)];

        if (SkipOutsideChange(string.Create(CultureInfo.InvariantCulture, $"copy {text.Length} characters of text: {start}")))
        {
            CopiedText = text;
            return null;
        }

        return TrySetClipboardText(text);
    }

    /// <summary>Puts the text on the clipboard of the system, where it stays when the app ends.</summary>
    /// <returns>Reason why the copy failed, or null.</returns>
    protected abstract string? TrySetClipboardText(string text);

    public int ShowErrorBox(string title, string text, params ReadOnlySpan<string> buttons)
    {
        ErrorShown.TrySetResult();

        // With a name in SDL_VIDEO_DRIVER, SDL asks only that driver for a box, which may be the one that failed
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

        return pressed;
    }

    public void Delay(TimeSpan time) => SDL_DelayPrecise((ulong)time.TotalNanoseconds);

    protected static void ThrowOnError(bool succeeded)
    {
        if (!succeeded)
        {
            throw new InvalidOperationException(SDL_GetError());
        }
    }

    /// <summary>Destroys all windows. Their contexts must not be current on another thread any more.</summary>
    public virtual void Dispose()
    {
        Queue.Close();
        ReleaseContext();

        foreach (var window in Windows.Values)
        {
            Destroy(window);
        }

        SDL_Quit();
    }
}
