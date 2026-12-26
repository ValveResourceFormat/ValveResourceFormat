using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.ResourceTypes.ModelAnimation2;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.Utils;

namespace ValveResourceFormat.App.Main;

/// <summary>
/// Shared wording and box for showing an error to the user.
/// </summary>
static class ErrorReport
{
    private const string NewerFormatHeading = "This file may use a format that this version of S2V does not support";
    private const string GenericHeading = "An error occurred";

    /// <summary>
    /// Logs the exception and shows a native error box, blocking until the box is closed.
    /// Can be called from any thread, and before the main window exists.
    /// </summary>
    /// <param name="platform">The platform that shows the box and copies the report.</param>
    /// <param name="exception">The exception to report.</param>
    /// <param name="context">What was being done when the exception happened, such as a file path.</param>
    public static void ShowError(IPlatform platform, Exception exception, string? context = null)
    {
        Log.Error(nameof(ErrorReport), context == null ? exception.ToString() : $"Failed on \"{context}\": {exception}");

        var report = new StringBuilder(512);
        AppendExceptionWithVersion(report, exception, context);

        var text = context == null ? exception.Message : $"{exception.Message}{Environment.NewLine}{context}";

        ShowBox(platform, GetHeading(exception), text, report.ToString());
    }

    /// <summary>
    /// Writes the exception in a code block, followed by the version line the issue bot reads.
    /// </summary>
    private static void AppendExceptionWithVersion(StringBuilder output, Exception exception, string? context)
    {
        output.AppendLine("```");

        if (context != null)
        {
            output.Append("Context: ");
            output.AppendLine(context);
            output.AppendLine();
        }

        output.AppendLine(exception.ToString());

        if (exception.Data[AnimationGraph.ExceptionDataKey] is string graphState)
        {
            output.AppendLine();
            output.AppendLine(AnimationGraph.ExceptionDataKey + ":");
            output.Append(graphState);
        }

        output.AppendLine();
        output.Append("S2V ");
        output.Append(Program.ProductVersion.Replace('+', ' '));
        output.Append(CultureInfo.InvariantCulture, $" on {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})");

        if (GLEnvironment.GpuRendererAndDriver != null)
        {
            output.Append(CultureInfo.InvariantCulture, $" ({GLEnvironment.GpuRendererAndDriver})");
        }

        output.AppendLine();
        output.AppendLine("```");
    }

    private static string GetHeading(Exception exception)
    {
        // These are mostly thrown for versions and types the parsers do not know yet, which a game update can introduce
        var mayBeNewerFormat = exception is UnexpectedMagicException or NotImplementedException or NotSupportedException;

        return mayBeNewerFormat ? NewerFormatHeading : GenericHeading;
    }

    /// <param name="platform">The platform that shows the box and copies the report.</param>
    /// <param name="heading">The first line of the box.</param>
    /// <param name="text">The text below the heading.</param>
    /// <param name="report">The text for the copy button.</param>
    private static void ShowBox(IPlatform platform, string heading, string text, string report)
    {
        if (Automation.TryReportError($"{heading}: {text}{Environment.NewLine}{report}"))
        {
            return;
        }

        var paragraph = Environment.NewLine + Environment.NewLine;
        var body = $"{heading}{paragraph}{text}{paragraph}S2V {Program.DisplayVersion}";

        const int CopyButton = 0;
        var button = platform.ShowErrorBox("Source 2 Viewer", body, "Copy to clipboard", "Close");

        if (button == CopyButton)
        {
            // Wait for the copy, because the process may end right after
            platform.SetClipboardText(report).Wait();
        }
    }
}
