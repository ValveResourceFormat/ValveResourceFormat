using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.UI.Base;

namespace Tests.Viewer
{
    public sealed class JobTest : IDisposable
    {
        private sealed class Resource : IDisposable
        {
            public bool IsDisposed { get; private set; }

            /// <summary>Id of the thread that disposed the result first.</summary>
            public int DisposingThread { get; private set; }

            public void Dispose()
            {
                if (!IsDisposed)
                {
                    DisposingThread = Environment.CurrentManagedThreadId;
                    IsDisposed = true;
                }
            }
        }

        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

        private readonly QueueThread UiThread = new();
        private readonly JobOwner Owner = new();

        public void Dispose() => UiThread.Dispose();

        /// <summary>Starts a job and waits until the method has reached the first await.</summary>
        private async Task<Job> Start(Func<Job, Task> work, [CallerMemberName] string title = "")
        {
            var job = await UiThread.Queue.Run(() => Owner.Start(title, work));
            await RunPosted();
            return job;
        }

        /// <summary>Runs an action on the UI thread, before any work that the action posts.</summary>
        private async Task Do(Action action)
        {
            await UiThread.Queue.Run(() =>
            {
                action();
                return true;
            });
        }

        /// <summary>Waits until the UI thread has run all work posted before the call.</summary>
        private Task RunPosted() => Do(() => { });

        /// <summary>Reports that the work of a job has begun. A cancel before that drops the work.</summary>
        /// <param name="begun">Source that the test awaits before the cancel.</param>
        /// <param name="work">Task that ends the work.</param>
        internal static T Begin<T>(TaskCompletionSource begun, T work) where T : Task
        {
            begun.SetResult();
            return work;
        }

        private static List<string> GetErrors(string title)
            => [.. Log.ReadFrom(0).Where(line => line.Category == Log.Category.ERROR && line.Message.Contains($"\"{title}\"", StringComparison.Ordinal)).Select(line => line.Message)];

        [Test]
        public async Task LateResultIsDisposed()
        {
            var source = new TaskCompletionSource<Resource>();
            var begun = new TaskCompletionSource();
            using var result = new Resource();
            Resource? shown = null;

            var job = await Start(async job => shown = await job.Run(() => Begin(begun, source.Task)));
            await begun.Task.WaitAsync(Timeout);

            // The result is ready before the cancel, but the UI thread is busy until then
            using var isResultThere = new ManualResetEventSlim();
            var cancel = Do(() =>
            {
                isResultThere.Wait();
                job.Cancel();
            });
            source.SetResult(result);
            isResultThere.Set();
            await cancel;
            await job.Ended.WaitAsync(Timeout);

            await Assert.That(shown).IsNull();
            await Assert.That(result.IsDisposed).IsTrue();
            await Assert.That(result.DisposingThread).IsEqualTo(UiThread.Id);
        }

        [Test]
        [Arguments(true)]
        [Arguments(false)]
        public async Task RunEndsOnlyOnceItsWorkHasStopped(bool isLong)
        {
            var work = new TaskCompletionSource();
            var begun = new TaskCompletionSource();
            var isPackageOpen = true;

            var job = await Start(async job =>
            {
                try
                {
                    if (isLong)
                    {
                        await job.RunLong(() => Begin(begun, work.Task));
                    }
                    else
                    {
                        await job.Run(() => Begin(begun, work.Task));
                    }
                }
                finally
                {
                    isPackageOpen = false;
                }
            });
            await begun.Task.WaitAsync(Timeout);

            await Do(job.Cancel);
            job.Token.WaitHandle.WaitOne(Timeout);
            await RunPosted();
            await Assert.That(isPackageOpen).IsTrue();

            work.SetResult();
            await job.Ended.WaitAsync(Timeout);
            await Assert.That(isPackageOpen).IsFalse();
        }

        [Test]
        public async Task WaitEndsAtOnceButNotInsideOfTheCancel()
        {
            var answer = new TaskCompletionSource<bool>();
            var hasEnded = false;
            var hadEnded = true;

            var job = await Start(async job =>
            {
                try
                {
                    await job.Wait(answer.Task);
                }
                finally
                {
                    hasEnded = true;
                }
            });

            await Do(() =>
            {
                job.Cancel();
                hadEnded = hasEnded;
            });
            await job.Ended.WaitAsync(Timeout);

            await Assert.That(hadEnded).IsFalse();
            await Assert.That(hasEnded).IsTrue();
        }

        [Test]
        [Arguments(true)]
        [Arguments(false)]
        public async Task ErrorAfterCancelIsLogged(bool waits)
        {
            var title = $"{nameof(ErrorAfterCancelIsLogged)} {waits}";
            var source = new TaskCompletionSource();
            var begun = new TaskCompletionSource();

            var job = await Start(async job =>
            {
                if (waits)
                {
                    await job.Wait(Begin(begun, source.Task));
                }
                else
                {
                    await job.Run(() => Begin(begun, source.Task));
                }
            }, title);
            await begun.Task.WaitAsync(Timeout);
            await Do(job.Cancel);
            job.Token.WaitHandle.WaitOne(Timeout);
            await Assert.That(GetErrors(title)).IsEmpty();

            source.SetException(new TimeZoneNotFoundException());
            await job.Ended.WaitAsync(Timeout);

            // The error of an abandoned task is logged on the thread pool
            SpinWait.SpinUntil(() => GetErrors(title).Count > 0, Timeout);
            await Assert.That(GetErrors(title)).Count().IsEqualTo(1);
        }
    }
}
