using System.Threading;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.Drawing;

/// <summary>
/// Values that a viewer shows to the UI. All values are copied together,
/// so the controls of a build show the same state of the viewer.
/// </summary>
/// <param name="uiQueue">Queue of the UI thread, which takes the values.</param>
/// <param name="viewerQueue">Queue of the viewer, which applies the changes of the user.</param>
internal sealed class ViewerValues(ThreadQueue uiQueue, ThreadQueue viewerQueue)
{
    private static readonly SendOrPostCallback TakeValues = static state => ((ViewerValues)state!).Take();

    private readonly List<ViewerValue> Values = [];

    /// <summary>Lock for the published copies, <see cref="PublishedNumber"/> and <see cref="IsTakePosted"/>.</summary>
    private readonly Lock CopyLock = new();

    /// <summary>Number of the last change that the published copies contain.</summary>
    private long PublishedNumber;

    /// <summary>Whether the UI thread still has to take the published copies.</summary>
    private bool IsTakePosted;

    /// <summary>Number of the last change that the viewer has applied. Viewer thread only.</summary>
    private long AppliedNumber;

    /// <summary>Number of the last change from <see cref="Send"/>, or 0 before the first one. UI thread only.</summary>
    public long SentNumber { get; private set; }

    /// <summary>Value of <see cref="PublishedNumber"/> in the taken copies. UI thread only.</summary>
    private long TakenNumber;

    /// <summary>Adds a value. Call before the viewer starts, or on the viewer thread during the load.</summary>
    /// <inheritdoc cref="ViewerValue{T}" path="/param"/>
    public ViewerValue<T> Add<T>(Func<T> read, Action<T>? change = null, Action<bool>? hold = null)
    {
        var value = new ViewerValue<T>(this, read, change, hold);
        Values.Add(value);
        return value;
    }

    /// <summary>Runs a change on the viewer thread. UI thread only.</summary>
    /// <returns>Number of the change for <see cref="IsApplied"/>.</returns>
    public long Send(Action change)
    {
        var number = ++SentNumber;

        viewerQueue.Post(() =>
        {
            // A change that fails counts too, and the control then shows the value of the viewer
            AppliedNumber = number;
            change();
        });

        return number;
    }

    /// <summary>Whether the taken values contain a change. UI thread only.</summary>
    /// <param name="number">Number from <see cref="Send"/>, or 0 for no change.</param>
    public bool IsApplied(long number) => TakenNumber >= number;

    /// <summary>Copies all values, and posts the copies to the UI thread when one has changed. Call on the viewer thread after each frame, or before slow work in one.</summary>
    public void Publish()
    {
        lock (CopyLock)
        {
            var hasChanged = PublishedNumber != AppliedNumber;
            PublishedNumber = AppliedNumber;

            foreach (var value in Values)
            {
                hasChanged |= value.Publish();
            }

            if (!hasChanged || IsTakePosted)
            {
                return;
            }

            IsTakePosted = true;
        }

        uiQueue.Post(TakeValues, this);
    }

    private void Take()
    {
        lock (CopyLock)
        {
            IsTakePosted = false;
            TakenNumber = PublishedNumber;

            foreach (var value in Values)
            {
                value.Take();
            }
        }
    }
}
