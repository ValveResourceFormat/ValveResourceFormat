using System.Threading;
using Source2Viewer.UI.Base;

namespace Tests.Viewer
{
    /// <summary>A thread that only runs its queue, until it is disposed.</summary>
    internal sealed class QueueThread : IDisposable
    {
        public ThreadQueue Queue { get; } = new();
        public int Id => thread.ManagedThreadId;

        private readonly Thread thread;
        private bool isEnding;

        public QueueThread()
        {
            thread = new Thread(Run) { IsBackground = true };
            thread.Start();
        }

        private void Run()
        {
            SynchronizationContext.SetSynchronizationContext(Queue);

            while (!isEnding)
            {
                Queue.Sleep();
                Queue.RunPending();
            }
        }

        public void Dispose()
        {
            Queue.Post(_ => isEnding = true, null);
            thread.Join();
            Queue.Close();
        }
    }
}
