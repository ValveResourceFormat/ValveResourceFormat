using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading;

namespace Source2Viewer.Drawing;

/// <summary>
/// Threads that draw with OpenGL, one for each work that runs at the same time. One of them stays for the next work,
/// because the driver of Nvidia keeps up to a megabyte for every thread that had a context, also after the thread has
/// ended. The others end, because it keeps much more for each one that goes on.
/// </summary>
internal static class ReusedThreads
{
    /// <summary>Name of each thread that draws with OpenGL.</summary>
    public const string Name = "RenderLoop";

    private static readonly BlockingCollection<Action> Work = [];
    private static readonly Lock WaitingLock = new();

    /// <summary>Whether a thread waits for work that was not added yet.</summary>
    private static bool IsThreadWaiting;

    /// <summary>Runs the work on a thread that does nothing else until it returns.</summary>
    /// <param name="work">The work, which must not throw, or the app ends.</param>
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

    /// <summary>Waits for the next work and runs it. Never inlined, because the waiting thread would keep the last viewer in memory.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void RunNext() => Work.Take().Invoke();
}
