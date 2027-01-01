#if DEBUG
using System.Threading;

namespace ValveResourceFormat.App.Drawing;

/// <summary>
/// Time of the scenes in all viewers. Tools hold the time, or advance one viewer by exact steps.
/// The camera and the input keep the real time. Any thread can call this class.
/// </summary>
internal sealed class AutomationClock
{
    /// <summary>Lock for <see cref="Stepping"/>, <see cref="Remaining"/> and <see cref="Interval"/>.</summary>
    private readonly Lock StepLock = new();

    /// <summary>Viewer that the running step is for, or null without one.</summary>
    private GLBaseControl? Stepping;

    /// <summary>Time that is left of the step in seconds.</summary>
    private float Remaining;

    /// <summary>Time for each frame of the step in seconds.</summary>
    private float Interval;

    /// <summary>Whether the time is held, also during a step.</summary>
    public bool IsHeld
    {
        get => Volatile.Read(ref field);
        private set => Volatile.Write(ref field, value);
    }

    /// <summary>Number of frames that the running step still needs, or 0 without one.</summary>
    public int RemainingFrames
    {
        get
        {
            lock (StepLock)
            {
                return Stepping == null ? 0 : (int)MathF.Ceiling(Remaining / Interval);
            }
        }
    }

    /// <summary>Holds the time, or goes back to real time. Ends a running step where it is.</summary>
    public void Hold(bool isHeld)
    {
        lock (StepLock)
        {
            IsHeld = isHeld;
            Stepping = null;
        }
    }

    /// <summary>Holds the time, and advances one viewer with its next frames. Replaces a running step.</summary>
    /// <param name="viewer">Viewer to advance.</param>
    /// <param name="seconds">Time to advance in seconds, more than 0.</param>
    /// <param name="interval">Time for each frame in seconds. The last frame gets the rest.</param>
    public void Step(GLBaseControl viewer, float seconds, float interval)
    {
        lock (StepLock)
        {
            IsHeld = true;
            Stepping = viewer;
            Remaining = seconds;
            Interval = interval;
        }
    }

    /// <summary>Gets the time for the next frame of a viewer, and takes it from the running step.</summary>
    /// <param name="viewer">Viewer that draws the frame.</param>
    /// <param name="frameTime">Real time since the last frame in seconds, which counts unless the time is held.</param>
    public float Advance(GLBaseControl viewer, float frameTime)
    {
        if (!IsHeld)
        {
            return frameTime;
        }

        lock (StepLock)
        {
            if (Stepping != viewer)
            {
                return 0f;
            }

            var step = MathF.Min(Interval, Remaining);
            Remaining -= step;

            // A rest from rounding would cost another frame
            if (Remaining < 1e-5f)
            {
                Stepping = null;
            }

            return step;
        }
    }
}
#endif
