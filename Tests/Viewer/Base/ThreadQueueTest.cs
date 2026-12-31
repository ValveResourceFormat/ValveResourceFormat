using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.UI.Base;

namespace Tests.Viewer
{
    public class ThreadQueueTest
    {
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
                        thread.Queue.Post(() => seen.Add((poster, number, Environment.CurrentManagedThreadId)));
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
        public async Task RunEndsWithTheWorkAndNeedsNoOtherThread()
        {
            var queue = new ThreadQueue();
            var previous = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(queue);

            var task = queue.Run(static () => true);
            queue.RunPending();
            var hasEnded = task.IsCompleted;
            SynchronizationContext.SetSynchronizationContext(previous);

            await Assert.That(hasEnded).IsTrue();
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

            queue.Post(() => hasRun = true);
            var before = queue.Run(() => hasRun = true);
            queue.Close();
            var after = queue.Run(() => hasRun = true);
            queue.Post(() => hasRun = true);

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

            queue.Post(() => throw new TimeZoneNotFoundException());
            queue.Post(() => hasRun = true);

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
