#if DEBUG
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.Mcp;

/// <summary>Tools for the application and its log.</summary>
internal sealed class AppTools(Application app)
{
    /// <summary>Number of the newest log lines that <see cref="GetLog"/> can return.</summary>
    private const int LogCapacity = 20_000;

    private static readonly TimeSpan StatusTimeout = TimeSpan.FromSeconds(2);

    private readonly long StartedAt = Stopwatch.GetTimestamp();

    private readonly IdRegistry<Tab> TabIds = new();

    [Tool("Return the viewer status and the open tabs. 'last_error' would have shown a dialog. Answers while another call runs. 'ui_busy' replaces the tabs when the UI thread is busy.", Concurrent = true)]
    private async Task<object> GetStatus(CancellationToken cancellationToken = default)
    {
        string? busy = null;
        List<object>? tabs = null;

        try
        {
            tabs = await app.OnUi(() => app.Pane.AllTabs.Select(DescribeTab).ToList(), cancellationToken, StatusTimeout).ConfigureAwait(false);
        }
        catch (ToolException e)
        {
            busy = e.Message;
        }

        return new
        {
            Pid = Environment.ProcessId,
            Version = Program.ProductVersion,
            UptimeSeconds = (int)Stopwatch.GetElapsedTime(StartedAt).TotalSeconds,
            Errors = ReportedErrors.Count > 0 ? ReportedErrors.Count : (int?)null,
            LastError = ReportedErrors.Latest,
            UiBusy = busy,
            Tabs = tabs,
        };
    }

    private object DescribeTab(Tab tab) => new
    {
        Tab = TabIds.IdOf(tab),
        tab.Title,
        Active = McpJson.Flag(tab == app.ActiveTab),
        Loading = McpJson.Flag(tab.State == TabState.Loading),
    };

    [Tool("Close the viewer. Do this before a rebuild, because a running viewer locks the build output.")]
    private object Quit()
    {
        // Answer first, so the caller gets a reply rather than a dropped connection
#pragma warning disable RS0030 // The server runs beside the UI and has no JobOwner
        Task.Delay(250).ContinueWith(_ => app.UiQueue.Post(_ => app.Close(), null), TaskScheduler.Default);
#pragma warning restore RS0030

        return new { Closing = true };
    }

    [Tool("Read the viewer log, oldest first. Each line is 'time L [component] message', where L is the first letter of the level. Repeats collapse into the last one with an (xN) count. Pass 'cursor' as 'since' to read only newer lines. 'dropped' counts the lines after 'since' that are too old to keep.", Concurrent = true)]
    private static object GetLog(
        [Description("Cursor from an earlier call.")] long since = 0,
        [Description("Lowest level to include.")] Log.Category level = Log.Category.WARN,
        [Description("Case insensitive regular expression that '[component] message' must match.")] string? include = null,
        [Description("Case insensitive regular expression for lines to omit.")] string? exclude = null,
        [Description("Maximum lines. Keeps the newest.")][Range(1, int.MaxValue)] int limit = 200)
    {
        var includePattern = Pattern(include, nameof(include));
        var excludePattern = Pattern(exclude, nameof(exclude));

        var cursor = Log.Count;
        var firstNew = (int)Math.Clamp(since, 0, cursor);
        var firstKept = Math.Max(firstNew, cursor - LogCapacity);
        var dropped = firstKept - firstNew;
        var matching = new List<Log.Line>();

        // Lines logged since the cursor was read are for the next call
        foreach (var line in Log.ReadFrom(firstKept).AsSpan(0, cursor - firstKept))
        {
            if (line.Category < level)
            {
                continue;
            }

            if (includePattern != null || excludePattern != null)
            {
                var text = $"[{line.Component}] {line.Message}";

                if (includePattern != null && !includePattern.IsMatch(text))
                {
                    continue;
                }

                if (excludePattern != null && excludePattern.IsMatch(text))
                {
                    continue;
                }
            }

            matching.Add(line);
        }

        var counts = matching.CountBy(line => (line.Category, line.Component, line.Message)).ToDictionary();

        // Keep the last repeat of each line, so that frequent lines stay among the newest
        var lines = new List<string>();
        var written = new HashSet<(Log.Category, string, string)>();

        for (var i = matching.Count - 1; i >= 0; i--)
        {
            var line = matching[i];
            var key = (line.Category, line.Component, line.Message);

            if (!written.Add(key))
            {
                continue;
            }

            var text = string.Create(CultureInfo.InvariantCulture, $"{line.Time:HH:mm:ss.fff} {"DIWE"[(int)line.Category]} [{line.Component}] {line.Message}");
            var count = counts[key];

            if (count > 1)
            {
                lines.Add($"{text} (x{count})");
            }
            else
            {
                lines.Add(text);
            }
        }

        lines.Reverse();

        return new
        {
            Cursor = cursor,
            Lines = lines.Count > limit ? lines[^limit..] : lines,
            Omitted = lines.Count > limit ? lines.Count - limit : (int?)null,
            Dropped = dropped > 0 ? dropped : (int?)null,
        };
    }

    /// <summary>Compiles a case insensitive regular expression, or returns null without a pattern.</summary>
    /// <param name="argument">Name of the tool argument, for the error message.</param>
    private static Regex? Pattern(string? pattern, string argument)
    {
        if (pattern == null)
        {
            return null;
        }

        try
        {
            return new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        }
        catch (RegexParseException e)
        {
            throw new ArgumentException($"'{argument}' is a regular expression, not a wildcard. {e.Message}");
        }
    }
}
#endif
