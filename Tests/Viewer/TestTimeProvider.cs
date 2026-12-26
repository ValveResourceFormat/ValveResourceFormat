using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Tests.Viewer
{
    /// <summary>Clock that only <see cref="Advance"/> moves, with timers that fire once.</summary>
    internal sealed class TestTimeProvider : TimeProvider
    {
        private sealed class TestTimer(TimerCallback callback, object? state, TimeSpan due) : ITimer
        {
            public TimeSpan Due { get; } = due;
            private bool isDisposed;

            public void Fire()
            {
                if (!isDisposed)
                {
                    callback(state);
                }
            }

            public bool Change(TimeSpan dueTime, TimeSpan period) => throw new NotSupportedException();

            public void Dispose() => isDisposed = true;

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }

        private readonly Lock timersLock = new();
        private readonly List<TestTimer> timers = [];
        private TimeSpan now;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            lock (timersLock)
            {
                var timer = new TestTimer(callback, state, now + dueTime);
                timers.Add(timer);
                return timer;
            }
        }

        public void Advance(TimeSpan time)
        {
            List<TestTimer> dueTimers;

            lock (timersLock)
            {
                now += time;
                dueTimers = [.. timers.Where(timer => timer.Due <= now)];
                timers.RemoveAll(dueTimers.Contains);
            }

            dueTimers.ForEach(timer => timer.Fire());
        }
    }
}
