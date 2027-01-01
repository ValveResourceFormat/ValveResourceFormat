using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using SkiaSharp;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Platform;

/// <summary>
/// SDL and operating system calls that any thread can make.
/// Calls that need the main thread are posted there without waiting.
/// </summary>
internal interface IPlatform
{
    /// <summary>Settings of the system for mouse, keyboard and transitions, which can change at any time.</summary>
    InputSettings InputSettings { get; }

    /// <summary>Whether the system prefers dark apps, which can change at any time.</summary>
    bool IsSystemDark { get; }

    /// <summary>Whether the app draws the logo, name and buttons of the window, and not the system.</summary>
    bool DrawsTitleBar { get; }

    /// <summary>Applies the colors of <see cref="Theme.Current"/> to the window frame that the system draws.</summary>
    void UpdateFrameTheme(PlatformWindow window);

    void ShowWindow(PlatformWindow window);

    void HideWindow(PlatformWindow window);

    /// <summary>Restores the window when it is minimized.</summary>
    void RestoreWindow(PlatformWindow window);

    /// <summary>Restores the window when it is minimized, and brings the window to the front if the system allows that.</summary>
    void RaiseWindow(PlatformWindow window);

    /// <summary>Makes the window cover its display, or brings the window back to the place and state before.</summary>
    void SetFullscreen(PlatformWindow window, bool isFullscreen);

    /// <summary>Takes the files that later starts of the app hand over, or stops with null. A later start then opens its own window.</summary>
    /// <param name="open">Callback with the arguments of a later start, called on any thread while that start waits. Null to stop.</param>
    void TakeFiles(Action<string[]>? open);

    /// <summary>Shows a badge on the taskbar button of the main window, also after the system has created the button again.</summary>
    /// <param name="window">Main window.</param>
    /// <param name="badge">Badge to show, or null for none.</param>
    void SetTaskbarBadge(PlatformWindow window, TaskbarBadge? badge);

    /// <summary>Gets the place and state of the window, in fullscreen those from before, or null when the system can't tell.</summary>
    WindowPlacement? GetPlacement(PlatformWindow window);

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
    /// Skips a frame when the window has another size by now, unless that goes on for too long.
    /// The context of the window must be current on the calling thread.
    /// </summary>
    /// <param name="window">Window that shows the frame.</param>
    /// <param name="frameSize">Size of the frame in pixels.</param>
    /// <returns>Whether the frame was presented. Otherwise the window requests another one.</returns>
    bool SwapBuffers(PlatformWindow window, Size frameSize);

    /// <summary>Changes the shape of the pointer over the content of all windows.</summary>
    void SetPointerShape(PointerShape shape);

    /// <summary>
    /// Hides the pointer, and holds it in the window so that moves never reach the edge of the screen.
    /// Also ends when the window loses the focus.
    /// </summary>
    /// <param name="window">Window that gets the moves.</param>
    /// <param name="place">Place in pixels of the window where the pointer shows again at the end, or null to end.</param>
    void HoldPointer(PlatformWindow window, Point? place);

    /// <summary>Whether <see cref="PickColor"/> can read the screen.</summary>
    bool CanPickColor { get; }

    /// <summary>
    /// Lets the user pick a color from any screen with a left click.
    /// Escape, another button, another active window or the token ends that without a color.
    /// </summary>
    /// <param name="window">Window that becomes active again after the end.</param>
    /// <param name="pointed">Callback for the opaque color under the pointer after each move, called on the main thread.</param>
    /// <param name="cancellationToken">Token that ends the picking. The task gives null then, or is cancelled when the user could not pick yet.</param>
    /// <returns>Task that ends with the opaque color, or null without one.</returns>
    Task<Color?> PickColor(PlatformWindow window, Action<Color> pointed, CancellationToken cancellationToken);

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
    /// <returns>Task that ends after the copy, already completed on the main thread. Fails when no attempt succeeds, which is also logged.</returns>
    Task SetClipboardText(string text);

    /// <summary>
    /// Copies a picture to the clipboard. Retries for about a second. Call in the background, because the picture is encoded first.
    /// A newer copy of a text or picture wins, also when that one is ready first.
    /// </summary>
    /// <param name="readPicture">Callback that reads the picture, which the method disposes.</param>
    /// <returns>Task that ends after the copy. Fails when no attempt succeeds, which is also logged.</returns>
    Task SetClipboardPicture(Func<Task<SKBitmap>> readPicture);

    /// <summary>Reads the text of the clipboard. Retries for about a second. Call on any thread except the main thread.</summary>
    /// <returns>Task that ends with the text, or with an empty one when the clipboard has none. Fails when no attempt succeeds.</returns>
    Task<string> GetClipboardText();

    /// <summary>Whether the clipboard has a text.</summary>
    bool HasClipboardText { get; }

    /// <summary>Reads the text of the clipboard, and queues an input of the window with that text.</summary>
    /// <param name="window">Window that gets the input.</param>
    /// <param name="paste">Input from <see cref="UiWindow.TakeRequestedPaste"/>, still without the text.</param>
    void PasteText(PlatformWindow window, InputEvent paste);

    /// <summary>
    /// Shows the native dialog to choose files that exist, and adds them to the recent files of the system.
    /// The window goes on drawing, but takes no input until the dialog closes.
    /// </summary>
    /// <param name="window">Window that owns the dialog.</param>
    /// <param name="title">Text in the title of the dialog, or null for the one of the system.</param>
    /// <param name="types">Types to choose from, of which the first one is selected.</param>
    /// <param name="folder">Folder that shows first. The system chooses one when the folder is empty or doesn't exist.</param>
    /// <param name="allowsMany">Whether the user can choose several files.</param>
    /// <returns>Task that ends with the full paths, or without any after a cancel. Fails when no dialog can show.</returns>
    Task<IReadOnlyList<string>> OpenFiles(PlatformWindow window, string? title, IReadOnlyList<FileType> types, string folder, bool allowsMany);

    /// <summary>
    /// Shows the native dialog to choose folders that exist.
    /// The window goes on drawing, but takes no input until the dialog closes.
    /// </summary>
    /// <param name="window">Window that owns the dialog.</param>
    /// <param name="title">Text in the title of the dialog, or null for the one of the system.</param>
    /// <param name="folder">Folder that shows first. The system chooses one when the folder is empty or doesn't exist.</param>
    /// <param name="allowsMany">Whether the user can choose several folders.</param>
    /// <returns>Task that ends with the full paths, or without any after a cancel. Fails when no dialog can show.</returns>
    Task<IReadOnlyList<string>> OpenFolder(PlatformWindow window, string? title, string folder, bool allowsMany);

    /// <summary>
    /// Shows the native dialog to save a file, and adds the path to the recent files of the system.
    /// The dialog asks before the user replaces a file, and adds no extension to the name.
    /// The window goes on drawing, but takes no input until the dialog closes.
    /// </summary>
    /// <param name="window">Window that owns the dialog.</param>
    /// <param name="title">Text in the title of the dialog.</param>
    /// <param name="name">Name in the field, with the extension of the first type.</param>
    /// <param name="types">Types to choose from, of which the first one is selected.</param>
    /// <param name="folder">Folder that shows first. The system chooses one when the folder is empty or doesn't exist.</param>
    /// <returns>Task that ends with the choice, or null after a cancel. Fails when no dialog can show.</returns>
    Task<ChosenFile?> SaveFile(PlatformWindow window, string title, string name, IReadOnlyList<FileType> types, string folder);

    /// <summary>Opens the system menu of the window.</summary>
    /// <param name="window">Window that the menu acts on.</param>
    /// <param name="position">Upper left corner of the menu in pixels of the window.</param>
    void OpenSystemMenu(PlatformWindow window, Point position);

    /// <summary>Opens an address in the default browser. Blocks the calling thread until the system has handled the request.</summary>
    /// <exception cref="System.ComponentModel.Win32Exception">The system can't open the address, such as without a browser.</exception>
    void OpenUrl(string url);

    /// <summary>Opens a file in the default app for its type. An executable file runs. Blocks the calling thread until the system has handled the request.</summary>
    /// <exception cref="System.ComponentModel.Win32Exception">The system can't open the file, such as without an app for the type. Linux only logs that one.</exception>
    void OpenWithDefaultApp(string path);

    /// <summary>
    /// Shows a file selected in its folder, or opens a folder, in the file manager of the system. Does nothing for a path that is gone.
    /// Blocks the calling thread until the system has handled the request.
    /// </summary>
    /// <exception cref="System.ComponentModel.Win32Exception">The system can't start the file manager.</exception>
    void RevealFile(string path);

    /// <summary>
    /// Shows a fatal error in a native box without an owner, and blocks until the box is closed.
    /// Also works while the UI thread is stuck.
    /// </summary>
    /// <param name="title">Text of the title bar.</param>
    /// <param name="text">Text of the box, which can have line breaks.</param>
    /// <param name="goesOn">Whether the app goes on after the box. The main thread then waits again for the UI thread when the window closes or the session ends.</param>
    /// <param name="buttons">Texts of the buttons from left to right. Enter and Escape press the last one.</param>
    /// <returns>Index of the pressed button, or -1 when the box can't show.</returns>
    int ShowErrorBox(string title, string text, bool goesOn, params ReadOnlySpan<string> buttons);

    /// <summary>Finds the refresh of the display that begins closest to a time.</summary>
    /// <param name="window">Window on the display.</param>
    /// <param name="time">Time as of <c>Stopwatch.GetElapsedTime(0)</c>.</param>
    /// <returns>Start of the refresh, or null when the system only knows the refreshes of a display with another rate.</returns>
    TimeSpan? FindRefresh(PlatformWindow window, TimeSpan time);

    /// <summary>Blocks the calling thread, more precisely than <see cref="System.Threading.Thread.Sleep(TimeSpan)"/>.</summary>
    void Delay(TimeSpan time);

    /// <summary>
    /// Opens an output on the default audio device, which also works without a device.
    /// Call in the background, because the calling thread waits for the main thread and the system.
    /// </summary>
    /// <param name="sampleRate">Sample rate in hertz.</param>
    /// <param name="channels">Number of channels, which can be more than the device has.</param>
    IAudioOutput OpenAudio(int sampleRate, int channels);
}
