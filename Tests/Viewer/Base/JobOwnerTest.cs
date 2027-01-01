using System.Threading.Tasks;
using ValveResourceFormat.UI.Base;

namespace Tests.Viewer
{
    public sealed class JobOwnerTest : IDisposable
    {
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

        private readonly QueueThread UiThread = new();
        private readonly JobOwner Owner = new();

        public void Dispose() => UiThread.Dispose();

        [Test]
        public async Task NewestJobWins()
        {
            var first = new TaskCompletionSource<string>();
            var second = new TaskCompletionSource<string>();
            var shown = new List<string>();
            Job? request = null;

            Job Restart(Task<string> title)
            {
                Owner.Restart(ref request, nameof(NewestJobWins), async job => shown.Add(await job.Run(() => title)));
                return request!;
            }

            var older = await UiThread.Queue.Run(() => Restart(first.Task));
            var newer = await UiThread.Queue.Run(() => Restart(second.Task));

            second.SetResult("second");
            await newer.Ended.WaitAsync(Timeout);
            first.SetResult("first");
            await older.Ended.WaitAsync(Timeout);

            await Assert.That(string.Join(' ', shown)).IsEqualTo("second");
        }

        [Test]
        public async Task ClosingCancelsTheJobsAndWaitsForThem()
        {
            var searching = new TaskCompletionSource();
            var exporting = new TaskCompletionSource();
            var hasGoneOn = false;

            async Task<Job> Start(string title, Task work)
            {
                var begun = new TaskCompletionSource();
                var job = await UiThread.Queue.Run(() => Owner.Start(title, async job =>
                {
                    await job.Run(() => JobTest.Begin(begun, work));
                    hasGoneOn = true;
                }));
                await begun.Task.WaitAsync(Timeout);
                return job;
            }

            await Start("Search", searching.Task);
            var export = await Start("Export", exporting.Task);
            var closed = await UiThread.Queue.Run(Owner.CloseAsync);

            exporting.SetResult();
            await export.Ended.WaitAsync(Timeout);
            await Assert.That(closed.IsCompleted).IsFalse();

            searching.SetResult();
            await closed.WaitAsync(Timeout);
            await Assert.That(hasGoneOn).IsFalse();
        }

        [Test]
        public async Task ErrorOfTheCallbackLeavesNoJobBehind()
        {
            var owner = new JobOwner(static (_, _) => throw new InvalidOperationException("Failed to show the error"));
            var job = await UiThread.Queue.Run(() => owner.Start(nameof(ErrorOfTheCallbackLeavesNoJobBehind), static _ => throw new InvalidOperationException("Failed")));

            await job.Ended.WaitAsync(Timeout);
            await Assert.That(await UiThread.Queue.Run(owner.GetRunningJobs)).IsEmpty();
        }

        [Test]
        public async Task ClosedOwnerStartsNothing()
        {
            var hasRun = false;

            var job = await UiThread.Queue.Run(() =>
            {
                _ = Owner.CloseAsync();
                return Owner.Start(nameof(ClosedOwnerStartsNothing), async _ => hasRun = true);
            });
            await job.Ended.WaitAsync(Timeout);

            await Assert.That(hasRun).IsFalse();
            await Assert.That(job.IsCancelled).IsTrue();
        }
    }
}
