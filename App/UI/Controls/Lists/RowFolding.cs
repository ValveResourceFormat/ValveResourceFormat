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

    /// <summary>Value of <see cref="ScrollArea.ContentHeight"/> at the start of <see cref="Motion"/>.</summary>
    private double StartHeight;

    public bool IsRunning { get; private set; }

    /// <summary>Index of the first row below the opened or closed ones. This row and all further ones move.</summary>
    public int Below { get; private set; }

    /// <summary>Number of rows in <see cref="TreeRows{T}.ClosedRows"/> that the picture can still show.</summary>
    public int ClosedCount { get; private set; }

    /// <summary>Distance in pixels from the final place of the rows from <see cref="Below"/> on, negative for up.</summary>
    public int Shift { get; private set; }

    /// <summary>Value for <see cref="ScrollArea.KeepOffset"/>.</summary>
    public double ThumbChange { get; private set; }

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
        ThumbChange = 0;
    }

    /// <summary>Goes on with the transition, and requests the next frame. Call in each painted build.</summary>
    /// <param name="ui">Builder of the window.</param>
    /// <param name="rowHeight">Height of a row in pixels.</param>
    /// <param name="area">Area that scrolls the rows, or null. They move at most by the visible height.</param>
    public void Update(Ui ui, int rowHeight, ScrollArea? area)
    {
        if (!IsRunning)
        {
            return;
        }

        if (Motion is not { } motion)
        {
            motion = Transition.Start(ui);
            Motion = motion;
            StartHeight = area?.ContentHeight ?? 0;
        }

        if (!motion.IsRunning(ui.Time))
        {
            End();
            return;
        }

        var viewHeight = area?.ContentPlace.Height ?? int.MaxValue;
        var height = Count * rowHeight;
        var distance = Math.Min(height, viewHeight);
        var rest = motion.Update(ui);
        var restDistance = (int)MathF.Round(distance * rest);

        // The opened rows beyond the distance are out of view
        Shift = IsOpening ? distance - height - restDistance : restDistance;

        var endHeight = IsOpening ? StartHeight + height : StartHeight - height;
        ThumbChange = GetThumbHeight(endHeight, viewHeight, rest) - endHeight - Shift;
    }

    /// <summary>Gets the height of the content that the thumb shows.</summary>
    /// <param name="endHeight">Height of the content after the change in pixels.</param>
    /// <param name="viewHeight">Height of the visible part in pixels.</param>
    /// <param name="rest">Part of the change that is left.</param>
    private double GetThumbHeight(double endHeight, double viewHeight, float rest)
    {
        // Change the visible part evenly and not the height, or the thumb of many rows jumps in a single frame
        var startPart = Math.Min(viewHeight / StartHeight, 1);
        var endPart = Math.Min(viewHeight / endHeight, 1);
        return viewHeight / double.Lerp(endPart, startPart, rest);
    }
}
