using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Transition of one list after a row was opened or closed. The rows change at once, and only the picture follows.</summary>
internal sealed class RowFolding
{
    /// <summary>Number of rows that were opened or closed.</summary>
    private int Count;

    private bool IsOpening;

    /// <summary>Transition from the first painted build on, or null before.</summary>
    private Transition? Motion;

    public bool IsRunning { get; private set; }

    /// <summary>Index of the first row below the opened or closed ones. This row and all further ones move.</summary>
    public int Below { get; private set; }

    /// <summary>Number of rows in <see cref="TreeRows{T}.ClosedRows"/> that the picture can still show.</summary>
    public int ClosedCount { get; private set; }

    /// <summary>Distance in pixels from the final place of the rows from <see cref="Below"/> on, negative for up.</summary>
    public int Shift { get; private set; }

    /// <summary>Starts the transition of opened rows.</summary>
    /// <param name="below">Value for <see cref="Below"/>.</param>
    /// <param name="count">Number of opened rows.</param>
    public void Open(int below, int count)
    {
        Start(below, count);
        IsOpening = true;
        ClosedCount = 0;
    }

    /// <summary>Starts the transition of closed rows.</summary>
    /// <param name="below">Value for <see cref="Below"/>.</param>
    /// <param name="count">Number of closed rows.</param>
    /// <param name="closedCount">Value for <see cref="ClosedCount"/>.</param>
    public void Close(int below, int count, int closedCount)
    {
        Start(below, count);
        IsOpening = false;
        ClosedCount = closedCount;
    }

    private void Start(int below, int count)
    {
        Below = below;
        Count = count;
        Motion = null;
        IsRunning = true;
    }

    public void End()
    {
        IsRunning = false;
        Shift = 0;
    }

    /// <summary>Goes on with the transition, and requests the next frame. Call in each painted build.</summary>
    /// <param name="ui">Builder of the window.</param>
    /// <param name="rowHeight">Height of a row in pixels.</param>
    /// <param name="viewHeight">Height of the visible part of the list in pixels, which is the largest distance that rows move.</param>
    public void Update(Ui ui, int rowHeight, int viewHeight)
    {
        if (!IsRunning)
        {
            return;
        }

        var motion = Motion ?? Transition.Start(ui);
        Motion = motion;

        if (!motion.IsRunning(ui.Time))
        {
            End();
            return;
        }

        var height = Count * rowHeight;
        var distance = Math.Min(height, viewHeight);
        var rest = (int)MathF.Round(distance * motion.Update(ui));

        // The opened rows beyond the distance are out of view
        Shift = IsOpening ? distance - height - rest : rest;
    }
}
