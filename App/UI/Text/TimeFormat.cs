using System.Globalization;
using System.Runtime.CompilerServices;

namespace ValveResourceFormat.UI.Text;

/// <summary>Formats times of any length. A format of <see cref="TimeSpan"/> has no hours above 23.</summary>
public static class TimeFormat
{
    /// <summary>Appends a time without creating a string.</summary>
    /// <param name="text">Text to append to.</param>
    /// <param name="time">Time, which is not negative.</param>
    /// <param name="hasHours">Whether to begin with all hours and a colon.</param>
    /// <param name="format">Format of minutes and seconds, such as <c>mm\:ss</c>.</param>
    public static void Append(ref DefaultInterpolatedStringHandler text, TimeSpan time, bool hasHours, string format)
    {
        if (hasHours)
        {
            text.AppendFormatted((int)time.TotalHours);
            text.AppendLiteral(":");
        }

        text.AppendFormatted(time, format);
    }

    /// <summary>Formats a time.</summary>
    /// <inheritdoc cref="Append"/>
    public static string Format(TimeSpan time, bool hasHours, string format)
    {
        var text = new DefaultInterpolatedStringHandler(0, 0, CultureInfo.InvariantCulture);
        Append(ref text, time, hasHours, format);
        return text.ToStringAndClear();
    }
}
