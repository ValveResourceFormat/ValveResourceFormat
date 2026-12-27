using System.Collections.Concurrent;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.UI.Core;

namespace Tests.Viewer
{
    /// <summary>Fake platform that records the calls.</summary>
    internal sealed class TestPlatform : IPlatform
    {
        public ConcurrentQueue<string> Calls { get; } = [];

        public ConcurrentQueue<TimeSpan> Delays { get; } = [];

        /// <summary>Size of the window at the last presented frame.</summary>
        public Size PresentedSize { get; private set; }

        /// <summary>Title, text and buttons of the last error box.</summary>
        public string? BoxText { get; private set; }

        /// <summary>Text of the button to press in each error box.</summary>
        public string PressedButton { get; set; } = "Close";

        public string? CopiedText { get; private set; }

        public PointerShape PointerShape { get; private set; }

        public InputSettings InputSettings { get; set; } = new(TimeSpan.FromSeconds(0.5), new Size(4, 4), CaretBlinkTime: null)
        {
            HoverTime = TimeSpan.FromSeconds(0.4),
            RepeatDelay = TimeSpan.FromSeconds(0.25),
            RepeatInterval = TimeSpan.FromSeconds(0.05),
            WheelLines = 3,
        };

        /// <summary>Place of the caret, or null while the window takes no text.</summary>
        public Rectangle? CaretPlace { get; private set; }

        public int ClearedCompositions { get; private set; }

        public void ShowWindow(PlatformWindow window) => Calls.Enqueue(nameof(ShowWindow));

        public void HideWindow(PlatformWindow window) => Calls.Enqueue(nameof(HideWindow));

        public void Quit() => Calls.Enqueue(nameof(Quit));

        /// <summary>Callback that creates the window of a viewer, or simulates a slow or failing main thread.</summary>
        public Func<Task<PlatformWindow>> MakeContextWindow { get; set; } = static () => Task.FromResult(new PlatformWindow(1, 1));

        /// <summary>Error to throw in <see cref="ReleaseContext"/>, or null.</summary>
        public Exception? ReleaseError { get; set; }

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

        public void ReleaseContext()
        {
            Calls.Enqueue(nameof(ReleaseContext));

            if (ReleaseError != null)
            {
                throw ReleaseError;
            }
        }

        public nint GetGLFunction(string name) => TestOpenGL.GetFunction(name);

        public void SwapBuffers(PlatformWindow window)
        {
            PresentedSize = window.Size;
            Calls.Enqueue(nameof(SwapBuffers));
        }

        /// <summary>Title of the window after the last change, or null.</summary>
        public string? WindowTitle { get; private set; }

        public void SetWindowTitle(PlatformWindow window, string title) => WindowTitle = title;

        public void SetPointerShape(PointerShape shape) => PointerShape = shape;

        public void SetTextInput(PlatformWindow window, Rectangle? caret)
        {
            window.TakesText = caret != null;
            CaretPlace = caret;
        }

        public void ClearComposition(PlatformWindow window) => ClearedCompositions++;

        public Task SetClipboardText(string text)
        {
            CopiedText = text;
            return Task.CompletedTask;
        }

        /// <summary>Text of the clipboard for <see cref="PasteText"/>, or null for none.</summary>
        public string? ClipboardText { get; set; }

        public bool HasClipboardText => ClipboardText != null;

        public void PasteText(PlatformWindow window) => window.AddInput(new InputEvent { Kind = InputKind.TextPasted, Text = ClipboardText });

        /// <summary>Addresses that were opened in the browser.</summary>
        public ConcurrentQueue<string> OpenedUrls { get; } = [];

        /// <summary>Error to throw in <see cref="OpenUrl"/>, or null.</summary>
        public Exception? OpenUrlError { get; set; }

        public void OpenUrl(string url)
        {
            OpenedUrls.Enqueue(url);

            if (OpenUrlError != null)
            {
                throw OpenUrlError;
            }
        }

        /// <summary>File types and folder of each file dialog.</summary>
        public ConcurrentQueue<(IReadOnlyList<FileType> Types, string Folder)> FileDialogs { get; } = [];

        /// <summary>Callback that returns the paths of a file dialog, which are none after a cancel.</summary>
        public Func<Task<IReadOnlyList<string>>> ChooseFiles { get; set; } = static () => Task.FromResult<IReadOnlyList<string>>([]);

        public Task<IReadOnlyList<string>> OpenFiles(PlatformWindow window, IReadOnlyList<FileType> types, string folder)
        {
            FileDialogs.Enqueue((types, folder));
            return ChooseFiles();
        }

        public void OpenSystemMenu(PlatformWindow window, Point position) => Calls.Enqueue($"{nameof(OpenSystemMenu)} {position.X},{position.Y}");

        public int ShowErrorBox(string title, string text, params ReadOnlySpan<string> buttons)
        {
            BoxText = $"{title}\n{text}\n[{string.Join("] [", buttons)}]";
            return buttons.IndexOf(PressedButton);
        }

        public void Delay(TimeSpan time)
        {
            Delays.Enqueue(time);
            Thread.Sleep((int)Math.Ceiling(time.TotalMilliseconds));
        }
    }
}
