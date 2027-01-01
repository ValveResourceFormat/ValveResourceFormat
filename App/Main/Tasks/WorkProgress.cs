using System.Diagnostics;
using System.Globalization;
using System.Threading;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.App.Main;

/// <summary>
/// Progress of long work, with the texts to show. The work reports from any thread as often as it likes, and the last values show twice a second.
/// Everything else is for the UI thread only.
/// </summary>
/// <param name="title">Description of the work, such as "Extracting files".</param>
internal sealed class WorkProgress(string title) : IProgress<string>, IProgress<int>
{
    private static readonly TimeSpan UpdateInterval = TimeSpan.FromMilliseconds(500);

    private readonly long Started = Stopwatch.GetTimestamp();

    /// <summary>Last reported step.</summary>
    private string LastStep = "Calculating…";

    /// <summary>Last reported number of steps that are done.</summary>
    private int LastValue;

    /// <summary>Last reported number of all steps, or 0 before.</summary>
    private int LastTotal;

    /// <summary>Time of the next <see cref="Show"/>.</summary>
    private TimeSpan NextUpdate;

    /// <summary>Title with percent, elapsed time and time left.</summary>
    public string Heading { get; private set; } = string.Empty;

    /// <summary>Current step of the work.</summary>
    public string Step { get; private set; } = string.Empty;

    /// <summary>Part of the work that is done, from 0 to 1, or null without a total.</summary>
    public float? Part { get; private set; }

    /// <summary>Time since the start of the work.</summary>
    public TimeSpan Elapsed => Stopwatch.GetElapsedTime(Started);

    /// <summary>Reports the current step. Any thread.</summary>
    public void Report(string value) => Volatile.Write(ref LastStep, value);

    /// <summary>Reports how many steps are done. Any thread.</summary>
    public void Report(int value) => Volatile.Write(ref LastValue, value);

    /// <summary>Reports the number of all steps. Ignored for a single step, which has no progress. Any thread.</summary>
    public void SetTotal(int total)
    {
        if (total > 1)
        {
            Volatile.Write(ref LastTotal, total);
        }
    }

    /// <summary>Shows the last reported values when it is time for that, and requests the next frame. Call in each build while the work runs.</summary>
    public void Update(Ui ui)
    {
        if (ui.Time >= NextUpdate)
        {
            NextUpdate = ui.Time + UpdateInterval;
            Show();
        }

        ui.WakeAt(NextUpdate);
    }

    private void Show()
    {
        var total = Volatile.Read(ref LastTotal);
        var value = Math.Clamp(Volatile.Read(ref LastValue), 0, total);

        Step = Volatile.Read(ref LastStep);
        Part = total > 0 ? (float)value / total : null;
        Heading = $"{title} {FormatProgress(value, total, Elapsed)}";
    }

    /// <summary>Shows a full bar and the time that the work took.</summary>
    /// <param name="elapsed">Time that the work took.</param>
    public void Complete(TimeSpan elapsed)
    {
        Part = 1;
        Heading = $"{title} (completed in {FormatTime(elapsed)})";
    }

    /// <summary>Stops the bar at the last value, and shows only the title. For work that was cancelled or has failed.</summary>
    public void Stop()
    {
        Show();
        Part ??= 0;
        Heading = title;
    }

    /// <summary>Formats percent, elapsed time and time left. Without a finished step, only the elapsed time.</summary>
    /// <param name="value">Number of steps that are done.</param>
    /// <param name="total">Number of all steps, or 0 when nobody knows.</param>
    /// <param name="elapsed">Time since the start.</param>
    internal static string FormatProgress(int value, int total, TimeSpan elapsed)
    {
        if (value == 0)
        {
            return $"({FormatTime(elapsed)} elapsed)";
        }

        var percent = (long)value * 100 / total;
        var rest = elapsed * (total - value) / value;
        return string.Create(CultureInfo.InvariantCulture, $"{percent}% ({FormatTime(elapsed)} elapsed, ~{FormatTime(rest)} left)");
    }

    /// <summary>Formats a time as minutes and seconds, with hours only from one hour on.</summary>
    internal static string FormatTime(TimeSpan time)
    {
        var hasHours = time.TotalHours >= 1;
        return TimeFormat.Format(time, hasHours, hasHours ? @"mm\:ss" : @"m\:ss");
    }
}
