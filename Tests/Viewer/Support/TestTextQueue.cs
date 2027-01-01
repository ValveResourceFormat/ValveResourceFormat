using System.Diagnostics;
using System.Drawing;
using System.Threading;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Text;

namespace Tests.Viewer
{
    /// <summary>Makes the calling thread a UI thread, on which <see cref="ValveResourceFormat.UI.Text.Fonts"/> can start background work.</summary>
    internal sealed class TestTextQueue : IDisposable
    {
        /// <summary>Time after which the background work counts as stuck.</summary>
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

        private readonly Fonts Fonts;
        private readonly SynchronizationContext? Previous = SynchronizationContext.Current;
        private readonly ThreadQueue Queue = new();

        public TestTextQueue(Fonts fonts)
        {
            Fonts = fonts;
            SynchronizationContext.SetSynchronizationContext(Queue);
        }

        /// <summary>Waits until all requested fonts and glyphs are there.</summary>
        public void RunUntilIdle()
        {
            var started = Stopwatch.GetTimestamp();

            while (!Fonts.IsIdle)
            {
                Queue.Sleep(Timeout);
                Queue.RunPending();

                if (Stopwatch.GetElapsedTime(started) > Timeout)
                {
                    throw new TimeoutException("The background work of the fonts did not end");
                }
            }
        }

        /// <summary>Builds the window until all texts have their fonts and glyphs.</summary>
        public void BuildUntilComplete(UiWindow window, Size size, float scale = 1)
        {
            window.Build(size, scale, TimeSpan.Zero);

            while (!Fonts.IsIdle)
            {
                RunUntilIdle();
                window.Build(size, scale, TimeSpan.Zero);
            }
        }

        public void Dispose()
        {
            SynchronizationContext.SetSynchronizationContext(Previous);
            Queue.Close();
        }
    }
}
