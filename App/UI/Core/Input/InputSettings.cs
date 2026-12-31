using System.Drawing;

namespace ValveResourceFormat.UI.Core;

/// <summary>Settings of the system for mouse, keyboard and transitions.</summary>
/// <param name="DoubleClickTime">Longest time between the two presses of a double click.</param>
/// <param name="DoubleClickSize">Area around the first press in which the second one counts, in pixels at 100% scale.</param>
/// <param name="CaretBlinkTime">Time after which the caret appears or disappears, or null for a caret that doesn't blink.</param>
public readonly record struct InputSettings(TimeSpan DoubleClickTime, Size DoubleClickSize, TimeSpan? CaretBlinkTime)
{
    /// <summary>Distance that the pointer moves with a held button before a drag starts, in pixels at 100% scale.</summary>
    public int DragDistance { get; init; }

    /// <summary>Time that the pointer rests on a control before the tooltip shows.</summary>
    public TimeSpan HoverTime { get; init; }

    /// <summary>Time until a held button repeats for the first time.</summary>
    public TimeSpan RepeatDelay { get; init; }

    /// <summary>Time between two repeats of a held button.</summary>
    public TimeSpan RepeatInterval { get; init; }

    /// <summary>Number of lines that a notch of the wheel scrolls, or null for a whole page.</summary>
    public int? WheelLines { get; init; }

    /// <summary>Whether the UI animates changes, such as scrolling.</summary>
    public bool RunsTransitions { get; init; }
}
