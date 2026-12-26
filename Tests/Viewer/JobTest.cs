using System.IO;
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
            public bool IsDisposed
            {
                get => Volatile.Read(ref field);
                private set => Volatile.Write(ref field, value);
            }

            public void Dispose() => IsDisposed = true;

            /// <summary>Waits until a late result was disposed on the thread pool.</summary>
            public bool WaitUntilDisposed() => SpinWait.SpinUntil(() => IsDisposed, Timeout);
        }

        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

        private readonly QueueThread UiThread = new();
        private readonly TestTimeProvider Time = new();
        private readonly JobOwner Owner;

        public JobTest()
        {
            Owner = new JobOwner(Time);
        }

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

        private static List<string> GetErrors([CallerMemberName] string title = "")
            => [.. Log.ReadFrom(0).Where(line => line.Category == Log.Category.ERROR && line.Message.Contains($"\"{title}\"", StringComparison.Ordinal)).Select(line => line.Message)];

        [Test]
        public async Task BeginsOnTheUiThreadBehindTheCodeThatStartsIt()
        {
            var threads = new List<int>();
            var hadBegun = true;
            Job? job = null;

            await Do(() =>
            {
                job = Owner.Start(nameof(BeginsOnTheUiThreadBehindTheCodeThatStartsIt), async job =>
                {
                    threads.Add(Environment.CurrentManagedThreadId);
                    threads.Add(await job.Run(() => Environment.CurrentManagedThreadId));
                    threads.Add(Environment.CurrentManagedThreadId);
                });
                hadBegun = threads.Count > 0;
            });
            await job!.Ended.WaitAsync(Timeout);

            await Assert.That(hadBegun).IsFalse();
            await Assert.That(threads[0]).IsEqualTo(UiThread.Id);
            await Assert.That(threads[1]).IsNotEqualTo(UiThread.Id);
            await Assert.That(threads[2]).IsEqualTo(UiThread.Id);
        }

        [Test]
        public async Task CancelledBeforeItBeginsItNeverRuns()
        {
            var hasRun = false;
            Job? job = null;

            await Do(() =>
            {
                job = Owner.Start(nameof(CancelledBeforeItBeginsItNeverRuns), async _ => hasRun = true);
                job.Cancel();
            });
            await job!.Ended.WaitAsync(Timeout);

            await Assert.That(hasRun).IsFalse();
        }

        [Test]
        [Arguments(true)]
        [Arguments(false)]
        public async Task EndedJobCannotBeCancelled(bool drops)
        {
            var job = await Start(async _ => { });
            await job.Ended.WaitAsync(Timeout);

            Action end = drops ? job.Drop : job.Cancel;
            await Do(end);

            await Assert.That(job.IsCancelled).IsFalse();
        }

        [Test]
        [Arguments(true)]
        [Arguments(false)]
        public async Task LateResultIsDisposed(bool waits)
        {
            var source = new TaskCompletionSource<Resource>();
            using var result = new Resource();
            Resource? shown = null;

            var job = await Start(async job =>
            {
                if (waits)
                {
                    shown = await job.Wait(source.Task);
                }
                else
                {
                    shown = await job.Run(() => source.Task);
                }
            });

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
            await Assert.That(result.WaitUntilDisposed()).IsTrue();
        }

        [Test]
        public async Task ResultInTimeIsKept()
        {
            using var result = new Resource();
            Resource? shown = null;

            var job = await Start(async job => shown = await job.Wait(job.Run(() => result)));
            await job.Ended.WaitAsync(Timeout);

            await Assert.That(shown).IsEqualTo(result);
            await Assert.That(result.IsDisposed).IsFalse();
        }

        [Test]
        public async Task RunEndsOnlyOnceItsWorkHasStopped()
        {
            var work = new TaskCompletionSource();
            var isPackageOpen = true;

            var job = await Start(async job =>
            {
                try
                {
                    await job.Run(() => work.Task);
                }
                finally
                {
                    isPackageOpen = false;
                }
            });

            await Do(job.Drop);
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
            var answer = new TaskCompletionSource<Resource>();
            using var result = new Resource();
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

            answer.SetResult(result);
            await Assert.That(result.WaitUntilDisposed()).IsTrue();
        }

        [Test]
        public async Task DelayFollowsTheClockOfTheOwner()
        {
            var steps = 0;

            var job = await Start(async job =>
            {
                await job.Delay(TimeSpan.FromMilliseconds(200));
                steps++;
                await job.Delay(TimeSpan.FromMilliseconds(200));
                steps++;
            });

            Time.Advance(TimeSpan.FromMilliseconds(199));
            await RunPosted();
            await Assert.That(steps).IsEqualTo(0);

            Time.Advance(TimeSpan.FromMilliseconds(1));
            await RunPosted();
            await Assert.That(steps).IsEqualTo(1);

            // The clock stands still, so only the cancel ends the second delay
            await Do(job.Cancel);
            await job.Ended.WaitAsync(Timeout);
            await Assert.That(steps).IsEqualTo(1);
        }

        [Test]
        [Arguments(true, true)]
        [Arguments(true, false)]
        [Arguments(false, true)]
        [Arguments(false, false)]
        public async Task CancelWaitsUntilTheJobCanBeCancelled(bool drops, bool keeps)
        {
            var readers = new TaskCompletionSource();
            var writing = new TaskCompletionSource();
            var steps = new List<string>();

            var job = await Start(async job =>
            {
                job.CanCancel = false;
                await job.Wait(readers.Task);
                await job.Run(() => writing.Task);
                steps.Add($"written, cancelled: {job.IsCancelled}, token: {job.Token.IsCancellationRequested}");

                job.CanCancel = true;
                steps.Add($"finished, cancelled: {job.IsCancelled}, token: {job.Token.IsCancellationRequested}");

                if (keeps)
                {
                    await job.RunAndKeep(OpenNextFile);
                }
                else
                {
                    await job.Run(OpenNextFile);
                }
            });

            bool OpenNextFile()
            {
                steps.Add("opened the next file");
                return true;
            }

            Action end = drops ? job.Drop : job.Cancel;
            await Do(end);
            readers.SetResult();
            writing.SetResult();
            await job.Ended.WaitAsync(Timeout);

            await Assert.That(string.Join('|', steps)).IsEqualTo("written, cancelled: False, token: False|finished, cancelled: True, token: True");
        }

        [Test]
        public async Task RunAndKeepGoesOnAfterCancelButNotAfterDrop()
        {
            var question = new TaskCompletionSource();
            var steps = new List<string>();

            var job = await Start(async job =>
            {
                var found = await job.RunAndKeep(() =>
                {
                    job.Token.WaitHandle.WaitOne();
                    return new List<int> { 2, 1 };
                });

                var sorted = await job.Run(() =>
                {
                    job.Token.ThrowIfCancellationRequested();
                    return found.Order().ToList();
                });

                steps.Add($"{string.Join(' ', sorted)}, cancelled: {job.IsCancelled}");
                question.SetResult();
                await job.Wait(new TaskCompletionSource().Task);
                steps.Add("went on after the drop");
            });

            await Do(job.Cancel);
            await question.Task.WaitAsync(Timeout);
            await Do(job.Cancel);
            await RunPosted();
            await Assert.That(job.Ended.IsCompleted).IsFalse();

            await Do(job.Drop);
            await job.Ended.WaitAsync(Timeout);

            await Assert.That(string.Join('|', steps)).IsEqualTo("1 2, cancelled: True");
            await Assert.That(GetErrors()).IsEmpty();
        }

        [Test]
        public async Task CancelDoesNothingOnceRunAndKeepHasFoundEverything()
        {
            var search = new TaskCompletionSource();
            var sorting = new TaskCompletionSource();
            var sorted = "";

            var job = await Start(async job =>
            {
                var found = await job.RunAndKeep(() => "everything");
                search.SetResult();
                await job.Wait(sorting.Task);
                sorted = $"{found}, cancelled: {job.IsCancelled}, token: {job.Token.IsCancellationRequested}";
            });

            await search.Task.WaitAsync(Timeout);
            await Do(job.Cancel);
            sorting.SetResult();
            await job.Ended.WaitAsync(Timeout);

            await Assert.That(sorted).IsEqualTo("everything, cancelled: False, token: False");
        }

        [Test]
        public async Task RunAndKeepKeepsNothingAfterDrop()
        {
            using var result = new Resource();
            Resource? shown = null;

            var job = await Start(async job => shown = await job.RunAndKeep(() =>
            {
                job.Token.WaitHandle.WaitOne();
                return result;
            }));

            await Do(() =>
            {
                job.Cancel();
                job.Drop();
            });
            await job.Ended.WaitAsync(Timeout);

            await Assert.That(shown).IsNull();
            await Assert.That(result.IsDisposed).IsTrue();
        }

        [Test]
        public async Task ErrorIsLoggedAndOtherJobsGoOn()
        {
            var export = new TaskCompletionSource();
            var isExported = false;

            var other = await Start(async job =>
            {
                await job.Run(() => export.Task);
                isExported = true;
            });
            var failed = await Start(job => job.Run(void () => throw new TimeZoneNotFoundException()));
            await failed.Ended.WaitAsync(Timeout);

            export.SetResult();
            await other.Ended.WaitAsync(Timeout);

            await Assert.That(isExported).IsTrue();
            await Assert.That(GetErrors()).Count().IsEqualTo(1);
            await Assert.That(GetErrors()[0]).Contains(nameof(TimeZoneNotFoundException));
        }

        [Test]
        public async Task EveryErrorOfATaskIsLogged()
        {
            static Task<bool[]> ExportWithResult() => Task.WhenAll(
                Task.FromException<bool>(new TimeZoneNotFoundException()),
                Task.FromException<bool>(new InvalidDataException()));

            static Task Export() => ExportWithResult();

            var run = await Start(job => job.Run(() => Export()));
            var runWithResult = await Start(job => job.Run(() => ExportWithResult()));
            var wait = await Start(job => job.Wait(Export()));
            var waitWithResult = await Start(job => job.Wait(ExportWithResult()));
            await Task.WhenAll(run.Ended, runWithResult.Ended, wait.Ended, waitWithResult.Ended).WaitAsync(Timeout);

            var errors = GetErrors();
            await Assert.That(errors).Count().IsEqualTo(4);
            await Assert.That(errors.All(error => error.Contains(nameof(TimeZoneNotFoundException), StringComparison.Ordinal))).IsTrue();
            await Assert.That(errors.All(error => error.Contains(nameof(InvalidDataException), StringComparison.Ordinal))).IsTrue();
        }

        [Test]
        public async Task TimeLimitIsAnError()
        {
            var job = await Start(job => job.Run(void () => throw new TaskCanceledException()));
            await job.Ended.WaitAsync(Timeout);

            await Assert.That(GetErrors()).Count().IsEqualTo(1);
        }

        [Test]
        [Arguments(true)]
        [Arguments(false)]
        public async Task ErrorAfterCancelIsLogged(bool waits)
        {
            var title = $"{nameof(ErrorAfterCancelIsLogged)} {waits}";
            var source = new TaskCompletionSource();

            var job = await Start(async job =>
            {
                if (waits)
                {
                    await job.Wait(source.Task);
                }
                else
                {
                    await job.Run(() => source.Task);
                }
            }, title);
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
