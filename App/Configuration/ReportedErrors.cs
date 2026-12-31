#if DEBUG
using System.Threading;

namespace ValveResourceFormat.App.Configuration;

/// <summary>Errors reported to the agent in place of the error dialog or box.</summary>
internal static class ReportedErrors
{
    private static readonly Lock Sync = new();

    public static int Count { get; private set; }

    public static string? Latest { get; private set; }

    public static void Report(string report)
    {
        using var _ = Sync.EnterScope();
        Count++;
        Latest = Summarize(report);
    }

    /// <summary>Cuts off the end of a long report.</summary>
    public static string Summarize(string text) => text.Length <= 3000 ? text : string.Concat(text.AsSpan(0, 3000), " ...");
}
#endif
