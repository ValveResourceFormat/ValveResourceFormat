namespace ValveResourceFormat.UI.Core;

/// <summary>
/// Wait that begins with the first build that asks, and ends in a painted build. A spinner waits so that a small file doesn't make it flash.
/// The default value has not begun.
/// </summary>
public struct BuildDelay
{
    /// <summary>Wait before a sign of running work shows. The content itself shows at once.</summary>
    private static readonly TimeSpan IndicatorLength = TimeSpan.FromMilliseconds(300);

    /// <summary>Time at which the wait began, or null before the first call of <see cref="HasPassed"/>.</summary>
    private TimeSpan? Started;

    private bool IsOver;

    /// <summary>Whether the wait is over. The first call begins it, and a later frame is requested for the end. Call in each build.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="length">Length of the wait, the same in each call. Null for the wait before a spinner, loading panel or other sign of running work.</param>
    /// <param name="elapsed">Part of the wait that was over before the first call.</param>
    public bool HasPassed(Ui ui, TimeSpan? length = null, TimeSpan elapsed = default)
    {
        Started ??= ui.Time - elapsed;
        var end = Started.Value + (length ?? IndicatorLength);

        // An input of a late frame must not reach a control that the last picture showed disabled
        IsOver |= ui.IsPainted && ui.Time >= end;

        if (!IsOver)
        {
            ui.WakeAt(end);
        }

        return IsOver;
    }
}
