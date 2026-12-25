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

    /// <summary>Port the server listens on, or null without <c>--mcp</c>.</summary>
    public static int? Port { get; private set; }

#if DEBUG
    /// <summary>Whether this process was started to be driven by an agent.</summary>
    public static bool IsEnabled => Port != null;
#else
    /// <summary>Always false, because only debug builds compile the server. It is a constant, so every check of it compiles away.</summary>
    public static bool IsEnabled => false;
#endif

    /// <summary>Prepended to the window title, so a viewer driven by an agent stands out from the others.</summary>
    public static string WindowTitlePrefix => Port == null ? string.Empty : string.Create(CultureInfo.InvariantCulture, $"[MCP:{Port}] ");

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

    /// <summary>Ends the process, because the server can't run as asked.</summary>
    [DoesNotReturn]
    public static void Fail(string message)
    {
#pragma warning disable RS0030 // Reports to stderr before exiting
        Console.Error.WriteLine(message);
#pragma warning restore RS0030
        Environment.Exit(1);
    }
}
