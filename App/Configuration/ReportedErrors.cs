#if DEBUG
using System.Threading;

namespace Source2Viewer.Configuration;

/// <summary>Errors raised while an agent drives the viewer, which would otherwise show in a box.</summary>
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

    private static string Summarize(string text) => text.Length <= 3000 ? text : string.Concat(text.AsSpan(0, 3000), " ...");
}
#endif
