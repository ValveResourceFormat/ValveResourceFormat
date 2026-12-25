using System.Collections.Concurrent;
using System.Drawing;
using System.Threading;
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

        public void Delay(TimeSpan time)
        {
            Delays.Enqueue(time);
            Thread.Sleep((int)Math.Ceiling(time.TotalMilliseconds));
        }
    }
}
