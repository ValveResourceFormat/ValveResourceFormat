using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Source2Viewer.Configuration;

/// <summary>
/// Whether an agent drives the viewer. Only debug builds compile the automation server, and all other
/// code asks here.
/// </summary>
internal static class Automation
{
    private const int DefaultPort = 13338;

    /// <summary>Port that the automation server listens on, or null without <c>--mcp</c>.</summary>
    public static int? Port { get; private set; }

#if DEBUG
    private static readonly bool IsLikeUser = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("S2V_LIKE_USER"));

    /// <summary>Whether this process was started to be driven by an agent. False with S2V_LIKE_USER, although the server runs.</summary>
    public static bool IsEnabled => Port != null && !IsLikeUser;
#else
    /// <summary>Whether an agent drives the app. Always false in release builds, which have no server, so every check compiles away.</summary>
    public static bool IsEnabled => false;
#endif

    /// <summary>Text in front of the window title, so that a viewer driven by an agent stands out from the others.</summary>
    public static string WindowTitlePrefix => IsEnabled ? string.Create(CultureInfo.InvariantCulture, $"[MCP:{Port}] ") : string.Empty;

    /// <summary>
    /// Removes <c>--mcp</c> or <c>--mcp=port</c> from <paramref name="args"/> before anything else
    /// reads them. The switch is then never forwarded to another instance or opened as a file.
    /// </summary>
    public static void TakeSwitch(ref string[] args)
    {
        static bool IsSwitch(string arg) => arg == "--mcp" || arg.StartsWith("--mcp=", StringComparison.Ordinal);

        foreach (var arg in Array.FindAll(args, IsSwitch))
        {
            if (arg == "--mcp")
            {
                Port = DefaultPort;
                continue;
            }

            if (!int.TryParse(arg.AsSpan("--mcp=".Length), CultureInfo.InvariantCulture, out var parsed) || parsed is < 1 or > 65535)
            {
                Fail($"Invalid port in '{arg}'.");
            }

            Port = parsed;
        }

        args = Array.FindAll(args, static arg => !IsSwitch(arg));

#if !DEBUG
        if (Port != null)
        {
            Fail("--mcp is only available in debug builds.");
        }
#endif
    }

    /// <summary>
    /// Hands an error to the automation server in place of the error box. Returns false when no
    /// agent is driving the viewer, so the caller shows the box as usual.
    /// </summary>
    public static bool TryReportError(string report)
    {
#if DEBUG
        if (IsEnabled)
        {
            ReportedErrors.Report(report);
            return true;
        }
#endif

        return false;
    }

    /// <summary>Ends the process, because it can't run as asked.</summary>
    [DoesNotReturn]
    public static void Fail(string message)
    {
#pragma warning disable RS0030 // Reports to stderr before exiting
        Console.Error.WriteLine(message);
#pragma warning restore RS0030
        Environment.Exit(1);
    }
}
