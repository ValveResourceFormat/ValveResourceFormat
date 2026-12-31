namespace ValveResourceFormat.UI.Core;

/// <summary>Blinking of the caret in a focused text.</summary>
internal struct CaretBlink
{
    /// <summary>Start time of the current blinking, with a visible caret.</summary>
    private TimeSpan Start;

    /// <summary>Shows the caret again, after an input.</summary>
    public void Restart(Ui ui) => Start = ui.Time;

    /// <summary>Requests the frame for the next change, unless the caret doesn't blink.</summary>
    /// <returns>Whether the caret shows in this frame.</returns>
    public readonly bool Update(Ui ui)
    {
        if (ui.InputSettings.CaretBlinkTime is not { } blinkTime)
        {
            return true;
        }

        var changes = (int)((ui.Time - Start) / blinkTime);
        ui.WakeAt(Start + (changes + 1) * blinkTime);
        return changes % 2 == 0;
    }
}
