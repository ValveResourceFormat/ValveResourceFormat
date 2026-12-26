using System.Threading.Tasks;
using Source2Viewer.UI.Base;

namespace Tests.Viewer
{
    public sealed class JobOwnerTest : IDisposable
    {
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

        private readonly QueueThread ui = new();
        private readonly JobOwner owner = new();

        public void Dispose() => ui.Dispose();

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
                owner.Restart(ref request, nameof(NewestJobWins), async job =>
                    shown.Add(keeps ? await job.RunAndKeep(() => title.Result) : await job.Run(() => title)));
                return request!;
            }

            var older = await ui.Queue.Run(() => Restart(first.Task));
            var newer = await ui.Queue.Run(() => Restart(second.Task));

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
                owner.Restart(ref layout, nameof(RestartDoesNotCancelAJobThatHasEnded), async _ => { });
                return layout!;
            }

            var older = await ui.Queue.Run(Restart);
            await older.Ended.WaitAsync(Timeout);
            await ui.Queue.Run(Restart);

            await Assert.That(older.IsCancelled).IsFalse();
        }

        [Test]
        public async Task ClosingDropsTheJobsAndWaitsForThem()
        {
            var reading = new TaskCompletionSource();
            var writing = new TaskCompletionSource();
            var steps = new List<string>();

            await ui.Queue.Run(() => owner.Start("Search", async job =>
            {
                // Continues after a cancel, but not after a drop
                await job.RunAndKeep(() => reading.Task.Wait(Timeout));
                steps.Add("showed the result");
            }));
            var save = await ui.Queue.Run(() => owner.Start("Save", async job =>
            {
                job.CanCancel = false;
                await job.Run(() => writing.Task);
                steps.Add("saved");
            }));

            // Both jobs have begun before CloseAsync runs
            var closed = await ui.Queue.Run(owner.CloseAsync);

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

            var job = await ui.Queue.Run(() =>
            {
                owner.CloseAsync();
                return owner.Start(nameof(ClosedOwnerStartsNothing), async _ => hasRun = true);
            });
            await job.Ended.WaitAsync(Timeout);

            await Assert.That(hasRun).IsFalse();
            await Assert.That(job.IsCancelled).IsTrue();
        }
    }
}
