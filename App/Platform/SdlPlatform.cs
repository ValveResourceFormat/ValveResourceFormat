using System.Diagnostics.CodeAnalysis;
using System.Threading;
using SDL;
using Source2Viewer.UI.Base;
using ValveResourceFormat.Renderer;
using static SDL.SDL3;

namespace Source2Viewer.Platform;

/// <summary>Event loop, windows and OpenGL contexts of SDL. Made, run and disposed by the main thread.</summary>
internal abstract unsafe class SdlPlatform : IPlatform, IDisposable
{
    /// <summary>Work for the main thread.</summary>
    protected ThreadQueue Queue { get; }

    private readonly Dictionary<SDL_WindowID, PlatformWindow> Windows = [];

    /// <summary>Hidden, and its context never draws. The main thread keeps it current, because SDL shares new contexts with that one.</summary>
    [SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "Disposed with all other windows")]
    private readonly PlatformWindow SharedWindow;

    private bool IsQuitting;

    protected SdlPlatform()
    {
        Queue = new ThreadQueue(WakeMain);
        SynchronizationContext.SetSynchronizationContext(Queue);

        // SDL is made for games. It keeps the display awake, and it paints a new window black
        SDL_SetHint(SDL_HINT_VIDEO_ALLOW_SCREENSAVER, "1"u8);
        SDL_SetHint(SDL_HINT_WINDOWS_ERASE_BACKGROUND_MODE, "0"u8);

        ThrowOnError(SDL_Init(SDL_InitFlags.SDL_INIT_VIDEO));

        SetContextAttributes();
        SharedWindow = CreateHiddenWindow("Source 2 Viewer OpenGL");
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

        var context = SDL_GL_CreateContext(handle);
        ThrowOnError(context != null);

        if (SharedWindow != null)
        {
            MakeCurrent(SharedWindow);
        }

        var window = new PlatformWindow((nint)handle, (nint)context);
        Windows.Add(SDL_GetWindowID(handle), window);
        UpdateRefreshInterval(window);
        return window;
    }

    /// <summary>Windows that show from now on leave the focus where it is.</summary>
    protected static void ShowWindowsWithoutFocus() => SDL_SetHint(SDL_HINT_WINDOW_ACTIVATE_WHEN_SHOWN, "0"u8);

    /// <summary>The window handle of Windows, or 0 on other systems.</summary>
    protected static nint GetSystemHandle(PlatformWindow window)
        => SDL_GetPointerProperty(SDL_GetWindowProperties((SDL_Window*)window.Handle), SDL_PROP_WINDOW_WIN32_HWND_POINTER, 0);

    /// <summary>Handles the events of all windows, until <see cref="Quit"/>.</summary>
    public void RunLoop()
    {
        while (!IsQuitting)
        {
            SDL_Event e;
            ThrowOnError(SDL_WaitEvent(&e));
            OnEvent(e);
        }
    }

    private void OnEvent(SDL_Event e)
    {
        switch (e.Type)
        {
            case SDL_EventType.SDL_EVENT_WINDOW_CLOSE_REQUESTED:
                Windows[e.window.windowID].CloseRequested?.Invoke();
                break;

            case SDL_EventType.SDL_EVENT_WINDOW_EXPOSED:
                Windows[e.window.windowID].FrameNeeded?.Invoke();
                break;

            case SDL_EventType.SDL_EVENT_WINDOW_DISPLAY_CHANGED:
                UpdateRefreshInterval(Windows[e.window.windowID]);
                break;

            case SDL_EventType.SDL_EVENT_DISPLAY_CURRENT_MODE_CHANGED:
                foreach (var window in Windows.Values)
                {
                    UpdateRefreshInterval(window);
                }

                break;
        }
    }

    private static void UpdateRefreshInterval(PlatformWindow window)
    {
        var mode = SDL_GetCurrentDisplayMode(SDL_GetDisplayForWindow((SDL_Window*)window.Handle));

        // Some displays don't say it, such as one of a remote desktop
        var isKnown = mode != null && mode->refresh_rate > 0;
        window.RefreshInterval = isKnown ? TimeSpan.FromSeconds(1 / mode->refresh_rate) : TimeSpan.Zero;
    }

    public void ShowWindow(PlatformWindow window) => Queue.Post(_ => ThrowOnError(SDL_ShowWindow((SDL_Window*)window.Handle)), null);

    public void HideWindow(PlatformWindow window) => Queue.Post(_ => ThrowOnError(SDL_HideWindow((SDL_Window*)window.Handle)), null);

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
            SDL_GL_DestroyContext((SDL_GLContextState*)window.Context);
            SDL_DestroyWindow((SDL_Window*)window.Handle);
            window.Dispose();
        }

        SDL_Quit();
    }
}
