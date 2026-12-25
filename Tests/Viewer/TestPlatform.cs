using System.Collections.Concurrent;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using Source2Viewer.Platform;

namespace Tests.Viewer
{
    /// <summary>Stands in for SDL and the operating system, and records the calls.</summary>
    internal sealed class TestPlatform : IPlatform
    {
        public ConcurrentQueue<string> Calls { get; } = [];

        public ConcurrentQueue<TimeSpan> Delays { get; } = [];

        /// <summary>Size of the window at the last frame that was presented.</summary>
        public Size PresentedSize { get; private set; }

        /// <summary>Title and text of the last error box.</summary>
        public string? BoxText { get; private set; }

        /// <summary>Text of the button that is pressed in each box.</summary>
        public string PressedButton { get; set; } = "Close";

        public string? CopiedText { get; private set; }

        public void ShowWindow(PlatformWindow window) => Calls.Enqueue(nameof(ShowWindow));

        public void HideWindow(PlatformWindow window) => Calls.Enqueue(nameof(HideWindow));

        public void Quit() => Calls.Enqueue(nameof(Quit));

        public void MakeCurrent(PlatformWindow window) => Calls.Enqueue(nameof(MakeCurrent));

        public void ReleaseContext() => Calls.Enqueue(nameof(ReleaseContext));

        public nint GetGLFunction(string name) => TestOpenGL.GetFunction(name);

        public void SwapBuffers(PlatformWindow window)
        {
            PresentedSize = window.Size;
            Calls.Enqueue(nameof(SwapBuffers));
        }

        public Task SetClipboardText(string text)
        {
            CopiedText = text;
            return Task.CompletedTask;
        }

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
