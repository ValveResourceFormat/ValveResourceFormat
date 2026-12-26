using System.Drawing;

namespace ValveResourceFormat.UI.Core;

/// <summary>Mouse and keyboard settings of the system.</summary>
/// <param name="DoubleClickTime">Longest time between the two presses of a double click.</param>
/// <param name="DoubleClickSize">Area around the first press in which the second one counts, in pixels at 100% scale.</param>
/// <param name="CaretBlinkTime">Time after which the caret appears or disappears, or null for a caret that doesn't blink.</param>
public readonly record struct InputSettings(TimeSpan DoubleClickTime, Size DoubleClickSize, TimeSpan? CaretBlinkTime);
