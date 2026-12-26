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
        [Arguments(true)]
        [Arguments(false)]
        public async Task NewestJobWins(bool keeps)
        {
            var first = new TaskCompletionSource<string>();
            var second = new TaskCompletionSource<string>();
            var shown = new List<string>();
            Job? request = null;

            Job Restart(Task<string> title)
            {
                Owner.Restart(ref request, nameof(NewestJobWins), async job =>
                {
                    if (keeps)
                    {
                        shown.Add(await job.RunAndKeep(() => title.Result));
                    }
                    else
                    {
                        shown.Add(await job.Run(() => title));
                    }
                });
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
        public async Task RestartDoesNotCancelAJobThatHasEnded()
        {
            Job? layout = null;

            Job Restart()
            {
                Owner.Restart(ref layout, nameof(RestartDoesNotCancelAJobThatHasEnded), async _ => { });
                return layout!;
            }

            var older = await UiThread.Queue.Run(Restart);
            await older.Ended.WaitAsync(Timeout);
            await UiThread.Queue.Run(Restart);

            await Assert.That(older.IsCancelled).IsFalse();
        }

        [Test]
        public async Task ClosingDropsTheJobsAndWaitsForThem()
        {
            var reading = new TaskCompletionSource();
            var writing = new TaskCompletionSource();
            var steps = new List<string>();

            await UiThread.Queue.Run(() => Owner.Start("Search", async job =>
            {
                // Continues after a cancel, but not after a drop
                await job.RunAndKeep(() => reading.Task.Wait(Timeout));
                steps.Add("showed the result");
            }));
            var save = await UiThread.Queue.Run(() => Owner.Start("Save", async job =>
            {
                job.CanCancel = false;
                await job.Run(() => writing.Task);
                steps.Add("saved");
            }));

            // Both jobs have begun before CloseAsync runs
            var closed = await UiThread.Queue.Run(Owner.CloseAsync);

            writing.SetResult();
            await save.Ended.WaitAsync(Timeout);
            await Assert.That(closed.IsCompleted).IsFalse();

            reading.SetResult();
            await closed.WaitAsync(Timeout);
            await Assert.That(string.Join(' ', steps)).IsEqualTo("saved");
        }

        [Test]
        public async Task ClosedOwnerStartsNothing()
        {
            var hasRun = false;

            var job = await UiThread.Queue.Run(() =>
            {
                Owner.CloseAsync();
                return Owner.Start(nameof(ClosedOwnerStartsNothing), async _ => hasRun = true);
            });
            await job.Ended.WaitAsync(Timeout);

            await Assert.That(hasRun).IsFalse();
            await Assert.That(job.IsCancelled).IsTrue();
        }
    }
}
