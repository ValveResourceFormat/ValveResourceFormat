using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading;

namespace ValveResourceFormat.App.Drawing;

/// <summary>
/// Threads that draw with OpenGL, one for each viewer that runs at the same time.
/// One idle thread is reused, because the Nvidia driver leaks up to a megabyte for each ended thread.
/// Other idle threads end, because the driver keeps much more memory for a running thread.
/// </summary>
internal static class ReusedThreads
{
    public const string Name = "RenderLoop";

    private static readonly BlockingCollection<Action> Work = [];
    private static readonly Lock WaitingLock = new();

    /// <summary>Whether an idle thread is free for the next <see cref="Run"/>.</summary>
    private static bool IsThreadWaiting;

    /// <summary>Runs the work on an idle or new thread.</summary>
    /// <param name="work">Work that must not throw, because an unhandled exception ends the app.</param>
    public static void Run(Action work)
    {
        lock (WaitingLock)
        {
            if (IsThreadWaiting)
            {
                IsThreadWaiting = false;
            }
            else
            {
                Start();
            }
        }

        Work.Add(work);
    }

    private static void Start()
    {
#pragma warning disable RS0030 // The threads that draw with OpenGL start here
        var thread = new Thread(RunWork)
        {
            Name = Name,
            IsBackground = true,
            Priority = ThreadPriority.AboveNormal,
        };
#pragma warning restore RS0030
        thread.Start();
    }

    private static void RunWork()
    {
        while (true)
        {
            RunNext();

            lock (WaitingLock)
            {
                if (IsThreadWaiting)
                {
                    return;
                }

                IsThreadWaiting = true;
            }
        }
    }

    /// <summary>Waits for the next work and runs it. Not inlined, so that an idle thread doesn't keep the last viewer in memory.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void RunNext() => Work.Take().Invoke();
}
