using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Drawing;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using SDL;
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

    /// <summary>Title of the hidden windows, which only system tools show.</summary>
    private const string ContextWindowTitle = "Source 2 Viewer OpenGL";

    /// <summary>Work posted to the main thread.</summary>
    protected ThreadQueue Queue { get; }

    private bool IsMainThread => SynchronizationContext.Current == Queue;

    private readonly Func<string, bool> SkipOutsideChange;

    // Not a method group in OnEvent, which would create a delegate for each event
    private readonly Func<string> ReadClipboard;

    private readonly Dictionary<SDL_WindowID, PlatformWindow> Windows = [];

    /// <summary>Hidden window whose context never draws. Stays current on the main thread, because SDL shares new contexts with the current one.</summary>
    [SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "Disposed with all other windows")]
    private PlatformWindow? SharedWindow;

    /// <summary>Hand cursor of the system, or null until the first use. Freed by <c>SDL_Quit</c>.</summary>
    private SDL_Cursor* HandCursor;

    /// <summary>Text cursor of the system, or null until the first use. Freed by <c>SDL_Quit</c>.</summary>
    private SDL_Cursor* TextCursor;

    /// <summary>Task source that the first fatal error completes, before the error box opens.</summary>
    private readonly TaskCompletionSource ErrorShown = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private bool IsQuitting;

    private readonly AppClipboard Clipboard;

    /// <summary>Whether an error box is open on the main thread. The loop of the box also runs the queue and window procedures.</summary>
    public static bool IsBoxOnMainThread { get; private set; }

    /// <summary>Last text that was not copied because of <see cref="SkipOutsideChange"/>.</summary>
    public string? SkippedText { get; private set; }

    /// <summary>Whether <see cref="SkipOutsideChange"/> skips every change, so that copied text stays in the app.</summary>
    public bool KeepsCopiedText { get; init; }

    public abstract InputSettings InputSettings { get; }

    /// <summary>Creates a platform that can already show and copy errors, such as a failure of <see cref="StartVideo"/>.</summary>
    /// <param name="skipOutsideChange">Callback that returns whether to skip an access outside of the app, given as an imperative phrase.</param>
    protected SdlPlatform(Func<string, bool> skipOutsideChange)
    {
        SkipOutsideChange = skipOutsideChange;
        ReadClipboard = ReadClipboardText;
        Queue = new ThreadQueue(WakeMain);
        Clipboard = new AppClipboard(Queue, TryCopyText);
        SynchronizationContext.SetSynchronizationContext(Queue);
    }

    /// <summary>Initializes the video subsystem of SDL. Call before creating a window.</summary>
    public static void StartVideo()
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
    }

    /// <summary>Whether the system prefers dark apps. Main thread only, after <see cref="StartVideo"/>.</summary>
    public static bool IsSystemDark() => SDL_GetSystemTheme() == SDL_SystemTheme.SDL_SYSTEM_THEME_DARK;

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

        if (SharedWindow != null)
        {
            // Reuse the pixel format, or SDL searches for one again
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

    /// <summary>Makes SDL show windows without activating them.</summary>
    protected static void ShowWindowsWithoutFocus() => SDL_SetHint(SDL_HINT_WINDOW_ACTIVATE_WHEN_SHOWN, "0"u8);

    /// <summary>Gets the HWND of the window, or 0 on systems other than Windows.</summary>
    protected static nint GetSystemHandle(PlatformWindow window)
        => SDL_GetPointerProperty(SDL_GetWindowProperties((SDL_Window*)window.Handle), SDL_PROP_WINDOW_WIN32_HWND_POINTER, 0);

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

    private void OnEvent(SDL_Event e)
    {
        switch (e.Type)
        {
            case SDL_EventType.SDL_EVENT_WINDOW_CLOSE_REQUESTED:
                var begun = FindWindow(e)?.CloseRequested?.Invoke() ?? Task.CompletedTask;

                // Stop waiting for an error box, which needs the main thread to copy the report
                WaitWithoutMessages(Task.WhenAny(begun, ErrorShown.Task));
                break;

            default:
                if (FindWindow(e) is { } window)
                {
                    SdlInput.Send(e, SDL_GetModState(), window, ReadClipboard);
                }

                break;
        }
    }

    /// <summary>Finds the window of an event, or returns null for a destroyed window.</summary>
    private PlatformWindow? FindWindow(SDL_Event e) => Windows.GetValueOrDefault(SDL_GetWindowID(SDL_GetWindowFromEvent(&e)));

    /// <summary>Reads the refresh rate of the display that the window is on. Main thread only.</summary>
    internal static void UpdateRefreshInterval(PlatformWindow window)
    {
        var mode = SDL_GetCurrentDisplayMode(SDL_GetDisplayForWindow((SDL_Window*)window.Handle));

        // Windows reports 0 or 1 for the default rate of a display, such as one of a remote desktop
        var isKnown = mode != null && mode->refresh_rate > 1;
        var rate = isKnown ? mode->refresh_rate : UsualRefreshRate;
        window.RefreshInterval = TimeSpan.FromSeconds(1 / rate);
    }

    public void ShowWindow(PlatformWindow window) => Queue.Post(_ => ThrowOnError(SDL_ShowWindow((SDL_Window*)window.Handle)), null);

    public void HideWindow(PlatformWindow window) => Queue.Post(_ => ThrowOnError(SDL_HideWindow((SDL_Window*)window.Handle)), null);

    public void SetWindowTitle(PlatformWindow window, string title) => Queue.Post(_ => ThrowOnError(SDL_SetWindowTitle((SDL_Window*)window.Handle, title)), null);

    public Task<PlatformWindow> CreateContextWindow() => Queue.Run(() => CreateHiddenWindow(ContextWindowTitle));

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

    public void SetPointerShape(PointerShape shape) => Queue.Post(_ => ThrowOnError(SDL_SetCursor(GetCursor(shape))), null);

    private SDL_Cursor* GetCursor(PointerShape shape) => shape switch
    {
        PointerShape.Hand => GetSystemCursor(ref HandCursor, SDL_SystemCursor.SDL_SYSTEM_CURSOR_POINTER),
        PointerShape.Text => GetSystemCursor(ref TextCursor, SDL_SystemCursor.SDL_SYSTEM_CURSOR_TEXT),
        _ => SDL_GetDefaultCursor(),
    };

    /// <summary>Creates a cursor of the system at the first use.</summary>
    private static SDL_Cursor* GetSystemCursor(ref SDL_Cursor* cursor, SDL_SystemCursor kind)
    {
        if (cursor == null)
        {
            cursor = SDL_CreateSystemCursor(kind);
            ThrowOnError(cursor != null);
        }

        return cursor;
    }

    public void SetTextInput(PlatformWindow window, Rectangle? caret) => Queue.Post(_ =>
    {
        var handle = (SDL_Window*)window.Handle;

        if (caret is not { } place)
        {
            window.TakesText = false;
            ThrowOnError(SDL_StopTextInput(handle));
            return;
        }

        var area = new SDL_Rect { x = place.X, y = place.Y, w = place.Width, h = place.Height };
        ThrowOnError(SDL_SetTextInputArea(handle, &area, 0));

        if (!window.TakesText)
        {
            window.TakesText = true;
            ThrowOnError(SDL_StartTextInput(handle));
        }
    }, null);

    public void ClearComposition(PlatformWindow window) => Queue.Post(_ => ThrowOnError(SDL_ClearComposition((SDL_Window*)window.Handle)), null);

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

    /// <summary>Reads the text of the clipboard, or <see cref="SkippedText"/> when <see cref="SkipOutsideChange"/> skips that.</summary>
    private string ReadClipboardText()
    {
        var text = SkipOutsideChange("read the text of the clipboard") ? SkippedText : SDL_GetClipboardText();
        return text ?? string.Empty;
    }

    public bool HasClipboardText => KeepsCopiedText ? SkippedText != null : HasSystemClipboardText;

    /// <summary>Whether the system clipboard has a text. Any thread.</summary>
    protected abstract bool HasSystemClipboardText { get; }

    public void PasteText(PlatformWindow window)
        => Queue.Post(_ => window.AddInput(new InputEvent { Kind = InputKind.TextPasted, Text = ReadClipboardText() }), null);

    /// <summary>Copies the text to the system clipboard. The text must stay there when the app ends.</summary>
    /// <returns>Reason why the copy failed, or null.</returns>
    protected abstract string? TrySetClipboardText(string text);

    public Task<IReadOnlyList<string>> OpenFiles(PlatformWindow window, IReadOnlyList<FileType> types, string folder)
    {
        var dialog = new OpenFilesDialog();
        Queue.Post(_ => dialog.Open(window, types, folder), null);
        return dialog.Files;
    }

    public abstract void OpenSystemMenu(PlatformWindow window, Point position);

    /// <summary>Makes SDL forget the held keys, whose release a menu of the system has taken.</summary>
    internal static void ReleaseKeys() => SDL_ResetKeyboard();

    public void OpenUrl(string url)
    {
        if (SkipOutsideChange($"open {url}"))
        {
            return;
        }

        Process.Start(new ProcessStartInfo(url)
        {
            UseShellExecute = true,
        });
    }

    public int ShowErrorBox(string title, string text, params ReadOnlySpan<string> buttons)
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

    /// <summary>Destroys all windows. No OpenGL context may be current on another thread.</summary>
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
