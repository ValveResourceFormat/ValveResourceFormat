using System.Collections.Concurrent;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using SkiaSharp;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.UI.Core;

namespace Tests.Viewer
{
    /// <summary>Fake platform that records the calls.</summary>
    internal sealed class TestPlatform : IPlatform
    {
        public ConcurrentQueue<string> Calls { get; } = [];

        /// <summary>Callback before a frame is presented, or null.</summary>
        public Action? Presenting { get; set; }

        /// <summary>Size of the window at the last presented frame.</summary>
        public Size PresentedSize { get; private set; }

        public string? CopiedText { get; set; }

        public PointerShape PointerShape { get; private set; }

        public InputSettings InputSettings { get; set; } = new(TimeSpan.FromSeconds(0.5), new Size(4, 4), CaretBlinkTime: null)
        {
            HoverTime = TimeSpan.FromSeconds(0.4),
            RepeatDelay = TimeSpan.FromSeconds(0.25),
            RepeatInterval = TimeSpan.FromSeconds(0.05),
            WheelLines = 3,
        };

        public bool IsSystemDark => false;

        public bool DrawsTitleBar { get; init; } = true;

        public void UpdateFrameTheme(PlatformWindow window) => Calls.Enqueue(nameof(UpdateFrameTheme));

        /// <summary>Place of the caret, or null while the window takes no text.</summary>
        public Rectangle? CaretPlace { get; private set; }

        public int ClearedCompositions { get; private set; }

        public void ShowWindow(PlatformWindow window) => Calls.Enqueue(nameof(ShowWindow));

        public void HideWindow(PlatformWindow window) => Calls.Enqueue(nameof(HideWindow));

        public void RestoreWindow(PlatformWindow window) => Calls.Enqueue(nameof(RestoreWindow));

        /// <summary>Last state passed to <see cref="SetFullscreen"/>.</summary>
        public bool IsFullscreen { get; private set; }

        public void SetFullscreen(PlatformWindow window, bool isFullscreen) => IsFullscreen = isFullscreen;

        public void RaiseWindow(PlatformWindow window) => Calls.Enqueue(nameof(RaiseWindow));

        /// <summary>Callback for the files of a second start, or null while the app takes none.</summary>
        public Action<string[]>? HandOver { get; private set; }

        public void TakeFiles(Action<string[]>? open) => HandOver = open;

        public void SetTaskbarBadge(PlatformWindow window, TaskbarBadge? badge)
        {
        }

        // Without a place, no test changes the settings when an app closes
        public WindowPlacement? GetPlacement(PlatformWindow window) => null;

        public void Quit() => Calls.Enqueue(nameof(Quit));

        /// <summary>Callback that creates the window of a viewer, or simulates a slow or failing main thread.</summary>
        public Func<Task<PlatformWindow>> MakeContextWindow { get; set; } = static () => Task.FromResult(new PlatformWindow(1, 1));

        public Task<PlatformWindow> CreateContextWindow()
        {
            Calls.Enqueue(nameof(CreateContextWindow));
            return MakeContextWindow();
        }

        public void DestroyWindow(PlatformWindow window)
        {
            window.Dispose();
            Calls.Enqueue(nameof(DestroyWindow));
        }

        public void MakeCurrent(PlatformWindow window)
        {
            TestOpenGL.StartContext();
            Calls.Enqueue(nameof(MakeCurrent));
        }

        public void ReleaseContext() => Calls.Enqueue(nameof(ReleaseContext));

        public nint GetGLFunction(string name) => TestOpenGL.GetFunction(name);

        public bool SwapBuffers(PlatformWindow window, Size frameSize)
        {
            if (window.Size != frameSize)
            {
                return false;
            }

            Presenting?.Invoke();
            PresentedSize = frameSize;
            Calls.Enqueue(nameof(SwapBuffers));
            return true;
        }

        /// <summary>Title of the window after the last change, or null.</summary>
        public string? WindowTitle { get; private set; }

        public void SetWindowTitle(PlatformWindow window, string title) => WindowTitle = title;

        public void SetPointerShape(PointerShape shape) => PointerShape = shape;

        /// <summary>Place where the hidden pointer shows again, or null while the pointer shows.</summary>
        public Point? HeldPointer { get; private set; }

        public void HoldPointer(PlatformWindow window, Point? place) => HeldPointer = place;

        public void SetTextInput(PlatformWindow window, Rectangle? caret) => CaretPlace = caret;

        public void ClearComposition(PlatformWindow window) => ClearedCompositions++;

        public Task SetClipboardText(string text)
        {
            CopiedText = text;
            return Task.CompletedTask;
        }

        public Task SetClipboardPicture(Func<Task<SKBitmap>> readPicture) => Task.CompletedTask;

        /// <summary>Text of the clipboard for <see cref="PasteText"/> and <see cref="GetClipboardText"/>, or null for none.</summary>
        public string? ClipboardText { get; set; }

        public bool HasClipboardText => ClipboardText != null;

        public Task<string> GetClipboardText() => Task.FromResult(ClipboardText ?? string.Empty);

        public void PasteText(PlatformWindow window, InputEvent paste) => window.AddInput(paste with { Text = ClipboardText });

        /// <summary>Addresses that were opened in the browser.</summary>
        public ConcurrentQueue<string> OpenedUrls { get; } = [];

        public void OpenUrl(string url) => OpenedUrls.Enqueue(url);

        public void OpenWithDefaultApp(string path) => Calls.Enqueue($"{nameof(OpenWithDefaultApp)} {path}");

        public void RevealFile(string path) => Calls.Enqueue($"{nameof(RevealFile)} {path}");

        /// <summary>Number of dialogs for files and folders that were opened.</summary>
        public int FileDialogCount { get; private set; }

        /// <summary>Callback that returns the paths of a file dialog, which are none after a cancel.</summary>
        public Func<Task<IReadOnlyList<string>>> ChooseFiles { get; set; } = static () => Task.FromResult<IReadOnlyList<string>>([]);

        public Task<IReadOnlyList<string>> OpenFiles(PlatformWindow window, string? title, IReadOnlyList<FileType> types, string folder, bool allowsMany)
        {
            FileDialogCount++;
            return ChooseFiles();
        }

        public Task<IReadOnlyList<string>> OpenFolder(PlatformWindow window, string? title, string folder, bool allowsMany)
        {
            FileDialogCount++;
            return ChooseFiles();
        }

        /// <summary>Choice in the next dialogs to save a file, or null for a cancel.</summary>
        public ChosenFile? SavedFile { get; set; }

        public Task<ChosenFile?> SaveFile(PlatformWindow window, string title, string name, IReadOnlyList<FileType> types, string folder) => Task.FromResult(SavedFile);

        public bool CanPickColor => true;

        /// <summary>Callback that plays the user of <see cref="PickColor"/>, who cancels at once by default.</summary>
        public Func<Action<Color>, CancellationToken, Task<Color?>> ChooseColor { get; set; } = static (_, _) => Task.FromResult<Color?>(null);

        public Task<Color?> PickColor(PlatformWindow window, Action<Color> pointed, CancellationToken cancellationToken) => ChooseColor(pointed, cancellationToken);

        public void OpenSystemMenu(PlatformWindow window, Point position) => Calls.Enqueue(nameof(OpenSystemMenu));

        public int ShowErrorBox(string title, string text, bool goesOn, params ReadOnlySpan<string> buttons) => buttons.IndexOf("Close");

        public TimeSpan? FindRefresh(PlatformWindow window, TimeSpan time) => null;

        public void Delay(TimeSpan time) => Thread.Sleep((int)Math.Ceiling(time.TotalMilliseconds));

        /// <summary>Callback that opens an audio output.</summary>
        public Func<IAudioOutput> MakeAudioOutput { get; set; } = static () => throw new NotSupportedException();

        public IAudioOutput OpenAudio(int sampleRate, int channels) => MakeAudioOutput();
    }
}
