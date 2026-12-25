using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Source2Viewer.UI.Base;

namespace Tests.Viewer
{
    public class ThreadQueueTest
    {
        /// <summary>A thread that only runs its queue, until it is disposed.</summary>
        private sealed class QueueThread : IDisposable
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

        [Test]
        public async Task RunsWorkOfManyThreadsInTheirOrder()
        {
            const int ThreadCount = 8;
            const int WorkCount = 1000;

            var seen = new List<(int Poster, int Number, int Thread)>();
            int queueThread;

            using (var thread = new QueueThread())
            {
                queueThread = thread.Id;

                Parallel.For(0, ThreadCount, new ParallelOptions { MaxDegreeOfParallelism = ThreadCount }, poster =>
                {
                    for (var i = 0; i < WorkCount; i++)
                    {
                        var number = i;
                        thread.Queue.Post(_ => seen.Add((poster, number, Environment.CurrentManagedThreadId)), null);
                    }
                });
            }

            await Assert.That(seen).Count().IsEqualTo(ThreadCount * WorkCount);
            await Assert.That(seen.All(item => item.Thread == queueThread)).IsTrue();

            for (var poster = 0; poster < ThreadCount; poster++)
            {
                var numbers = seen.Where(item => item.Poster == poster).Select(item => item.Number);
                await Assert.That(numbers.SequenceEqual(Enumerable.Range(0, WorkCount))).IsTrue();
            }
        }

        [Test]
        public async Task AwaitReturnsToTheThread()
        {
            using var thread = new QueueThread();

            static async Task<int> GetThreadAfterAwait()
            {
                await Task.Run(() => Thread.Sleep(10));
                return Environment.CurrentManagedThreadId;
            }

            var started = await thread.Queue.Run(GetThreadAfterAwait);
            await Assert.That(await started).IsEqualTo(thread.Id);
        }

        [Test]
        public async Task SendThrows()
        {
            var queue = new ThreadQueue();

            await Assert.That(() => queue.Send(_ => { }, null)).Throws<NotSupportedException>();
        }

        [Test]
        public async Task RunGivesBackResultAndException()
        {
            using var thread = new QueueThread();

            await Assert.That(await thread.Queue.Run(() => Environment.CurrentManagedThreadId)).IsEqualTo(thread.Id);
            await Assert.That(async () => await thread.Queue.Run<int>(() => throw new TimeZoneNotFoundException())).Throws<TimeZoneNotFoundException>();
        }

        [Test]
        public async Task RunEndsWithItsTokenWhileTheThreadIsBusy()
        {
            var queue = new ThreadQueue();
            var hasRun = false;
            using var cancel = new CancellationTokenSource();

            var task = queue.Run(() => hasRun = true, cancel.Token);
            await cancel.CancelAsync();

            await Assert.That(async () => await task).Throws<OperationCanceledException>();

            queue.RunPending();
            await Assert.That(hasRun).IsFalse();
        }

        [Test]
        public async Task CloseEndsWhatHasNotBegun()
        {
            var queue = new ThreadQueue();
            var hasRun = false;

            queue.Post(_ => hasRun = true, null);
            var before = queue.Run(() => hasRun = true);
            queue.Close();
            var after = queue.Run(() => hasRun = true);
            queue.Post(_ => hasRun = true, null);

            await Assert.That(async () => await before).Throws<OperationCanceledException>();
            await Assert.That(async () => await after).Throws<OperationCanceledException>();

            queue.RunPending();
            await Assert.That(hasRun).IsFalse();
        }

        [Test]
        public async Task ThrowingWorkLeavesTheRest()
        {
            var wakeCount = 0;
            var queue = new ThreadQueue(() => wakeCount++);
            var hasRun = false;

            queue.Post(_ => throw new TimeZoneNotFoundException(), null);
            queue.Post(_ => hasRun = true, null);

            await Assert.That(queue.RunPending).Throws<TimeZoneNotFoundException>();
            await Assert.That(wakeCount).IsEqualTo(2);

            queue.RunPending();
            await Assert.That(hasRun).IsTrue();
        }

        [Test]
        public async Task WorkThatPostsItselfDoesNotHoldTheThread()
        {
            var queue = new ThreadQueue();
            var runs = 0;

            void PostAgain(object? _)
            {
                runs++;
                queue.Post(PostAgain, null);
            }

            queue.Post(PostAgain, null);
            queue.RunPending();
            await Assert.That(runs).IsEqualTo(1);

            queue.RunPending();
            await Assert.That(runs).IsEqualTo(2);
        }
    }
}
