using System.Threading.Tasks;

namespace Source2Viewer.Platform;

/// <summary>
/// All calls of SDL and the operating system, from any thread. Those that have to run on the main thread are posted
/// to it, and no method waits for them.
/// </summary>
internal interface IPlatform
{
    void ShowWindow(PlatformWindow window);

    void HideWindow(PlatformWindow window);

    /// <summary>Ends the loop of the main thread, after all calls that were posted to it before.</summary>
    void Quit();

    /// <summary>
    /// Makes a window that never shows, for its OpenGL context, which shares objects with all others and is not
    /// current on any thread.
    /// </summary>
    /// <param name="title">Title of the window, which only tools of the system show.</param>
    Task<PlatformWindow> CreateContextWindow(string title);

    /// <summary>Destroys a window and its OpenGL context, which must not be current on any thread.</summary>
    void DestroyWindow(PlatformWindow window);

    /// <summary>Makes the OpenGL context of the window current on the calling thread.</summary>
    void MakeCurrent(PlatformWindow window);

    /// <summary>Leaves the calling thread without an OpenGL context.</summary>
    void ReleaseContext();

    /// <summary>Finds a function of OpenGL, or returns 0. A context has to be current.</summary>
    nint GetGLFunction(string name);

    /// <summary>Presents the back buffer of the window that is current on the calling thread, without waiting for the display.</summary>
    void SwapBuffers(PlatformWindow window);

    /// <summary>
    /// Puts the text on the clipboard. That is tried for about a second, also while the app closes, and a copy that
    /// failed is only logged. A newer copy ends the tries of an older one.
    /// On the main thread, the task has ended when this returns.
    /// </summary>
    Task SetClipboardText(string text);

    /// <summary>
    /// Shows an error that ends the app in a box of the system without an owner, and waits on the calling thread
    /// until it is closed. Also works while the UI thread is stuck.
    /// </summary>
    /// <param name="title">Text of the title bar.</param>
    /// <param name="text">Text of the box, which can have line breaks.</param>
    /// <param name="buttons">Texts of the buttons from left to right. Enter and Escape press the last one.</param>
    /// <returns>Index of the pressed button, or -1 when the box can't show.</returns>
    int ShowErrorBox(string title, string text, params ReadOnlySpan<string> buttons);

    /// <summary>Blocks the calling thread for this time, more exactly than <see cref="System.Threading.Thread.Sleep(TimeSpan)"/>.</summary>
    void Delay(TimeSpan time);
}
