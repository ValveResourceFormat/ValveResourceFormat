using System.Drawing;
using System.Threading.Tasks;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Platform;

/// <summary>
/// SDL and operating system calls that any thread can make.
/// Calls that need the main thread are posted there without waiting.
/// </summary>
internal interface IPlatform
{
    /// <summary>Settings of the system for mouse, keyboard and transitions, which can change at any time.</summary>
    InputSettings InputSettings { get; }

    void ShowWindow(PlatformWindow window);

    void HideWindow(PlatformWindow window);

    /// <summary>Changes the title of the window and the taskbar button.</summary>
    void SetWindowTitle(PlatformWindow window, string title);

    /// <summary>Ends the event loop of the main thread, after all calls posted earlier.</summary>
    void Quit();

    /// <summary>
    /// Creates a hidden window with an OpenGL context that shares objects with all others.
    /// The context is not current on any thread.
    /// </summary>
    Task<PlatformWindow> CreateContextWindow();

    /// <summary>Destroys a window and its OpenGL context, which must not be current on any thread.</summary>
    void DestroyWindow(PlatformWindow window);

    /// <summary>Makes the OpenGL context of the window current on the calling thread.</summary>
    void MakeCurrent(PlatformWindow window);

    /// <summary>Releases the OpenGL context of the calling thread.</summary>
    void ReleaseContext();

    /// <summary>Finds an OpenGL function, or returns 0. Needs a current context.</summary>
    nint GetGLFunction(string name);

    /// <summary>
    /// Presents the back buffer of the window without waiting for the display.
    /// The context of the window must be current on the calling thread.
    /// </summary>
    void SwapBuffers(PlatformWindow window);

    /// <summary>Changes the shape of the pointer over the content of all windows.</summary>
    void SetPointerShape(PointerShape shape);

    /// <summary>Starts or stops the text input of the window, and moves the input method to the caret.</summary>
    /// <param name="window">Window with the caret.</param>
    /// <param name="caret">Place of the caret in pixels of the window, or null when the focused control takes no text.</param>
    void SetTextInput(PlatformWindow window, Rectangle? caret);

    /// <summary>Makes the input method drop the incomplete text of the window.</summary>
    void ClearComposition(PlatformWindow window);

    /// <summary>
    /// Copies the text to the clipboard. Retries for about a second, also while the app closes.
    /// A newer copy cancels the retries of an older one.
    /// </summary>
    /// <returns>Task that ends after the copy, already completed on the main thread. A failure is only logged.</returns>
    Task SetClipboardText(string text);

    /// <summary>Whether the clipboard has a text.</summary>
    bool HasClipboardText { get; }

    /// <summary>Reads the text of the clipboard, and queues the text as an input of the window.</summary>
    void PasteText(PlatformWindow window);

    /// <summary>
    /// Shows the native dialog to choose files that exist, and adds them to the recent files of the system.
    /// The window goes on drawing, but takes no input until the dialog closes.
    /// </summary>
    /// <param name="window">Window that owns the dialog.</param>
    /// <param name="types">Types to choose from, of which the first one is selected.</param>
    /// <param name="folder">Folder that shows first. The system chooses one when the folder is empty or doesn't exist.</param>
    /// <returns>Task that ends with the full paths, or without any after a cancel. Fails when no dialog can show.</returns>
    Task<IReadOnlyList<string>> OpenFiles(PlatformWindow window, IReadOnlyList<FileType> types, string folder);

    /// <summary>Opens the system menu of the window.</summary>
    /// <param name="window">Window that the menu acts on.</param>
    /// <param name="position">Upper left corner of the menu in pixels of the window.</param>
    void OpenSystemMenu(PlatformWindow window, Point position);

    /// <summary>Opens an address in the default browser. Blocks the calling thread until the system has handled the request.</summary>
    /// <exception cref="System.ComponentModel.Win32Exception">The system can't open the address, such as without a browser.</exception>
    void OpenUrl(string url);

    /// <summary>
    /// Shows a fatal error in a native box without an owner, and blocks until the box is closed.
    /// Also works while the UI thread is stuck.
    /// </summary>
    /// <param name="title">Text of the title bar.</param>
    /// <param name="text">Text of the box, which can have line breaks.</param>
    /// <param name="buttons">Texts of the buttons from left to right. Enter and Escape press the last one.</param>
    /// <returns>Index of the pressed button, or -1 when the box can't show.</returns>
    int ShowErrorBox(string title, string text, params ReadOnlySpan<string> buttons);

    /// <summary>Blocks the calling thread, more precisely than <see cref="System.Threading.Thread.Sleep(TimeSpan)"/>.</summary>
    void Delay(TimeSpan time);
}
