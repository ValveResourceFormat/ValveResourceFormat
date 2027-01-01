#if DEBUG
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.Mcp;

/// <summary>Tools for the application and its log.</summary>
internal sealed class AppTools(Application app, TabFinder tabFinder)
{
    private static readonly TimeSpan StatusTimeout = TimeSpan.FromSeconds(2);

    private readonly long StartedAt = Stopwatch.GetTimestamp();

    [Tool("Return the viewer status and the open tabs. 'vsync' is the swap interval (0 is off) and the only frame cap. 'last_error' would have shown a dialog. A map tab has 'simulation' unless it is stopped. Answers while another call runs. 'ui_busy' replaces the tabs when the UI thread is busy.", Concurrent = true)]
    private async Task<object> GetStatus(
        [Description("Add memory use in MB after a full compacting GC. The pools release a buffer only after up to a minute without use.")] bool memory = false,
        CancellationToken cancellationToken = default)
    {
        string? busy = null;
        List<object>? tabs = null;

        try
        {
            tabs = await app.OnUi(() => app.Pane.AllTabs.Select(tabFinder.Describe).ToList(), cancellationToken, StatusTimeout).ConfigureAwait(false);
        }
        catch (ToolException e)
        {
            busy = e.Message;
        }

        return new
        {
            Pid = Environment.ProcessId,
            Version = AppInfo.ProductVersion,
            UptimeSeconds = (int)Stopwatch.GetElapsedTime(StartedAt).TotalSeconds,
            Settings.Config.Vsync,
            Msaa = Settings.Config.AntiAliasingSamples,
            Paused = McpJson.Flag(app.Clock.IsHeld),
            Stepping = McpJson.Flag(app.Clock.RemainingFrames > 0),
            Errors = McpJson.Positive(ReportedErrors.Count),
            LastError = ReportedErrors.Latest,
            UiBusy = busy,
            Tabs = tabs,
            Memory = memory ? DescribeMemory() : null,
        };
    }

    [Tool("Close the viewer. Do this before a rebuild, because a running viewer locks the build output.")]
    private object Quit()
    {
        // Answer first, so the caller gets a reply rather than a dropped connection
#pragma warning disable RS0030 // The server runs beside the UI and has no JobOwner
        Task.Delay(250).ContinueWith(_ => app.UiQueue.Post(app.Closing.RequestClose), TaskScheduler.Default);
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
        var includePattern = ToolPattern.Create(include, nameof(include));
        var excludePattern = ToolPattern.Create(exclude, nameof(exclude));

        var cursor = Log.Count;
        var firstNew = (int)Math.Clamp(since, 0, cursor);
        var firstKept = Math.Max(firstNew, cursor - Log.KeptLines);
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

        for (var i = matching.Count - 1; i >= 0; i--)
        {
            var line = matching[i];

            if (!counts.Remove((line.Category, line.Component, line.Message), out var count))
            {
                continue;
            }

            var text = string.Create(CultureInfo.InvariantCulture, $"{line.Time:HH:mm:ss.fff} {"DIWE"[(int)line.Category]} [{line.Component}] {line.Message}");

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
            Omitted = McpJson.Positive(lines.Count - limit),
            Dropped = McpJson.Positive(dropped),
        };
    }

    /// <summary>Measures the memory after everything that is not used any more was collected.</summary>
    private static object DescribeMemory()
    {
        GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
        GC.WaitForPendingFinalizers();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);

        using var process = Process.GetCurrentProcess();
        var info = GC.GetGCMemoryInfo();

        return new
        {
            PrivateMb = ToMegabytes(process.PrivateMemorySize64),
            WorkingSetMb = ToMegabytes(process.WorkingSet64),
            ManagedLiveMb = ToMegabytes(GC.GetTotalMemory(forceFullCollection: false)),
            ManagedHeapMb = ToMegabytes(info.HeapSizeBytes),
            ManagedFragmentedMb = ToMegabytes(info.FragmentedBytes),
            GcCounts = new[] { GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2) },
        };
    }

    private static double ToMegabytes(long bytes) => Math.Round(bytes / (1024.0 * 1024.0), 1);
}
#endif
