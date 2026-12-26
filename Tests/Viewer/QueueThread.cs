using System.Threading;
using ValveResourceFormat.UI.Base;

namespace Tests.Viewer
{
    /// <summary>Thread that runs a <see cref="ThreadQueue"/> until disposed.</summary>
    internal sealed class QueueThread : IDisposable
    {
        public ThreadQueue Queue { get; } = new();
        public int Id => Thread.ManagedThreadId;

        private readonly Thread Thread;
        private bool IsEnding;

        public QueueThread()
        {
            Thread = new Thread(Run) { IsBackground = true };
            Thread.Start();
        }

        private void Run()
        {
            SynchronizationContext.SetSynchronizationContext(Queue);

            while (!IsEnding)
            {
                Queue.Sleep();
                Queue.RunPending();
            }
        }

        public void Dispose()
        {
            Queue.Post(_ => IsEnding = true, null);
            Thread.Join();
            Queue.Close();
        }
    }
}
