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
            private bool IsDisposed;

            public void Fire()
            {
                if (!IsDisposed)
                {
                    callback(state);
                }
            }

            public bool Change(TimeSpan dueTime, TimeSpan period) => throw new NotSupportedException();

            public void Dispose() => IsDisposed = true;

            public ValueTask DisposeAsync()
            {
                Dispose();
                return ValueTask.CompletedTask;
            }
        }

        private readonly Lock TimersLock = new();
        private readonly List<TestTimer> Timers = [];
        private TimeSpan Now;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            lock (TimersLock)
            {
                var timer = new TestTimer(callback, state, Now + dueTime);
                Timers.Add(timer);
                return timer;
            }
        }

        public void Advance(TimeSpan time)
        {
            List<TestTimer> dueTimers;

            lock (TimersLock)
            {
                Now += time;
                dueTimers = [.. Timers.Where(timer => timer.Due <= Now)];
                Timers.RemoveAll(dueTimers.Contains);
            }

            dueTimers.ForEach(timer => timer.Fire());
        }
    }
}
