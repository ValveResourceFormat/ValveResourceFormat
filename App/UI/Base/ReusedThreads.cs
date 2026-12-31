using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Threading;

namespace ValveResourceFormat.UI.Base;

/// <summary>
/// Background threads, one for each work that runs at the same time.
/// Idle ones are reused, because the Nvidia driver leaks memory for each ended thread of the process.
/// </summary>
/// <param name="name">Name of the threads in a debugger.</param>
/// <param name="priority">Priority of the threads.</param>
/// <param name="largestIdleCount">Number of idle threads that stay. Others end.</param>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "Lives as long as the process")]
public sealed class ReusedThreads(string name, ThreadPriority priority, int largestIdleCount)
{
    private readonly BlockingCollection<Action> Work = [];
    private readonly Lock IdleLock = new();

    /// <summary>Number of idle threads that no call of <see cref="Run"/> has taken yet.</summary>
    private int IdleCount;

    /// <summary>Runs the work at once, on an idle or new thread.</summary>
    /// <param name="work">Work that must not throw, because an unhandled exception ends the app.</param>
    public void Run(Action work)
    {
        lock (IdleLock)
        {
            if (IdleCount > 0)
            {
                IdleCount--;
            }
            else
            {
                Start();
            }
        }

        Work.Add(work);
    }

    private void Start()
    {
#pragma warning disable RS0030 // The threads for jobs and viewers start here
        var thread = new Thread(RunWork)
        {
            Name = name,
            IsBackground = true,
            Priority = priority,
        };
#pragma warning restore RS0030

        // Start would keep the AsyncLocal values of the first caller
        thread.UnsafeStart();
    }

    private void RunWork()
    {
        while (true)
        {
            RunNext();

            lock (IdleLock)
            {
                if (IdleCount == largestIdleCount)
                {
                    return;
                }

                IdleCount++;
            }
        }
    }

    /// <summary>Waits for the next work and runs it. Not inlined, so that an idle thread doesn't keep the last work in memory.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void RunNext() => Work.Take().Invoke();
}
