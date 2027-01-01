using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.IO;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.ResourceTypes.ModelAnimation2;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.Utils;

namespace ValveResourceFormat.App.Main;

/// <summary>
/// Shared wording for showing an error to the user, in the dialog, the native box or the tab that failed.
/// </summary>
static partial class ErrorReport
{
    /// <summary>Largest length of <see cref="CreateIssueUrl"/>. <c>ShellExecute</c> of Windows refuses addresses above 2,083 characters.</summary>
    internal const int LargestUrlLength = 2000;

    /// <summary>Largest length of the escaped file in <see cref="CreateIssueUrl"/>, which leaves space for the exception.</summary>
    private const int LargestFileLength = 500;

    /// <summary>
    /// Logs the exception and shows the error dialog in the main window, and the app goes on. UI thread only.
    /// An error that is already shown opens no second dialog.
    /// </summary>
    /// <param name="app">The app that shows the dialog.</param>
    /// <param name="exception">The exception to report.</param>
    /// <param name="owner">The owner of the failed job, or null for the app. The dialog closes with the owner.</param>
    /// <param name="context">What was being done when the exception happened, such as a file path.</param>
    public static void ShowError(Application app, Exception exception, JobOwner? owner = null, string? context = null)
    {
        LogError(exception, context);

        if (Automation.TryReportError(FormatForAutomation(exception, context)))
        {
            return;
        }

        UpdateChecker.OnErrorShown();

        var heading = GetHeading(exception);
        var text = GetText(exception, context);
        var report = CreateReport(exception, context);

        var showing = (owner ?? app.Jobs).Start("Show error", async job =>
        {
            if (!app.ShownErrors.Add(report))
            {
                return;
            }

            try
            {
                await new ErrorDialog(app, heading, text, report).Ask(app.Windows[0].Content, job);
            }
            catch (Exception e) when (!job.IsCancelled)
            {
                // The dialog would fail again for its own error
                ShowErrorBox(app.Platform, e, goesOn: true);
            }
            finally
            {
                app.ShownErrors.Remove(report);
            }
        });

        // The job begins later, and Tab.AskingJob has to find it before the failed job ends
        showing.IsAsking = true;
    }

    private const string NewerFormatHeading = "This file may use a format that this version of S2V does not support";
    private const string GenericHeading = "An error occurred";

    /// <summary>
    /// Logs the exception and shows a native error box, blocking until the box is closed.
    /// Can be called from any thread, and before the main window exists.
    /// </summary>
    /// <param name="platform">The platform that shows the box and copies the report.</param>
    /// <param name="exception">The exception to report.</param>
    /// <param name="context">What was being done when the exception happened, such as a file path.</param>
    /// <param name="goesOn">Whether the app goes on after the box.</param>
    public static void ShowErrorBox(IPlatform platform, Exception exception, string? context = null, bool goesOn = false)
    {
        LogError(exception, context);

        if (Automation.TryReportError(FormatForAutomation(exception, context)))
        {
            return;
        }

        UpdateChecker.OnErrorShown();

        var paragraph = Environment.NewLine + Environment.NewLine;
        var body = $"{GetHeading(exception)}{paragraph}{GetText(exception, context)}{paragraph}";
        var advice = GetAdvice();

        if (advice.Length > 0)
        {
            body += advice + paragraph;
        }

        body += $"S2V {AppInfo.DisplayVersion}";

        const int CopyButton = 0;
        var button = platform.ShowErrorBox(AppInfo.Name, body, goesOn, "Copy to clipboard", "Close");

        if (button != CopyButton)
        {
            return;
        }

        var copying = platform.SetClipboardText(CreateReport(exception, context));

        if (goesOn)
        {
            // Don't wait for the main thread, which can wait for the UI thread again
            return;
        }

        try
        {
            // The process may end right after
            copying.Wait();
        }
        catch (AggregateException)
        {
            // The platform has logged the error
        }
    }

    /// <summary>
    /// Creates the address of <see cref="Links.NewIssueUrl"/> with the version, the file and the exception filled in.
    /// Contains no folder of the user. The end of a long stack is left out.
    /// </summary>
    /// <param name="exception">The exception to report.</param>
    /// <param name="context">Path of the file, or null without one.</param>
    public static string CreateIssueUrl(Exception exception, string? context)
    {
        var file = context ?? string.Empty;
        List<string> packagePaths = [];
        var innerPath = file;

        if (VpkLink.IsVpkLink(file))
        {
            (packagePaths, innerPath) = VpkLink.Parse(file);
        }

        var pathOnDisk = packagePaths.Count > 0 ? packagePaths[0] : innerPath;
        var fileName = Path.GetFileName(innerPath);

        // The folder of an addon has a name from the user
        var isInAddon = pathOnDisk.Replace('\\', '/').Contains("_addons/", StringComparison.OrdinalIgnoreCase);
        var isPublic = GameFolderLocator.IsSteamAppPath(pathOnDisk) && !isInAddon;
        var shownFile = isPublic ? file : fileName;
        var logs = exception.ToString().ReplaceLineEndings("\n");

        var hasFolder = Path.GetFileName(pathOnDisk) != pathOnDisk;

        if (!isPublic && hasFolder)
        {
            // DiskPath doesn't find a path that is relative or begins with steam:
            var shownPath = packagePaths.Count > 0 ? "<path>" : fileName;
            logs = logs.Replace(pathOnDisk, shownPath, StringComparison.OrdinalIgnoreCase);
        }

        logs = DiskPath().Replace(logs, path => HideFolders(path, fileName));

        var url = new StringBuilder(Links.NewIssueUrl, LargestUrlLength);
        url.Append("&version=");
        url.Append(Uri.EscapeDataString(DescribeSystem(AppInfo.ReportVersion)));
        url.Append("&file=");
        AppendEscaped(url, shownFile, url.Length + LargestFileLength);
        url.Append("&logs=");
        AppendEscaped(url, logs, LargestUrlLength);

        return url.ToString();
    }

    /// <summary>Adds an escaped text to an address, and leaves out the end of a text that is too long.</summary>
    /// <param name="url">Address to extend.</param>
    /// <param name="text">Text of a parameter.</param>
    /// <param name="largestLength">Largest length of the whole address afterwards.</param>
    private static void AppendEscaped(StringBuilder url, string text, int largestLength)
    {
        // Escape each character alone, because a cut must not break an escaped one
        foreach (var character in text.EnumerateRunes())
        {
            var escaped = Uri.EscapeDataString(character.ToString());

            if (url.Length + escaped.Length > largestLength)
            {
                break;
            }

            url.Append(escaped);
        }
    }

    /// <summary>
    /// Path from a drive, a network share or the root folder of Linux and macOS. No web address or relative path.
    /// The name reaches until a quote, or a character that no file name has. An apostrophe before a letter or digit is no quote.
    /// </summary>
    [GeneratedRegex("""(?:(?<![A-Za-z])[A-Za-z]:[\\/]|(?:\\\\|(?<!https?:)//)(?:\?[\\/]UNC[\\/])?|(?<![\w.)/])/(?=[\w.]))(?:[^\\/:*?"<>|\n]*[\\/])*(?<name>(?:[^\\/:*?"<>|\n']|'(?=\w))*)""", RegexOptions.ExplicitCapture)]
    private static partial Regex DiskPath();

    /// <summary>Shortens a path to the name for the failed file and for source files. Any other name can be a folder.</summary>
    private static string HideFolders(Match path, string failedFile)
    {
        var name = path.Groups["name"].Value;
        var isFailedFile = failedFile.Length > 0 && name.StartsWith(failedFile, StringComparison.OrdinalIgnoreCase);
        var isSourceFile = name.EndsWith(".cs", StringComparison.Ordinal);

        return isFailedFile || isSourceFile ? name : "<path>";
    }

    /// <summary>Writes an error with the stack to the log.</summary>
    /// <inheritdoc cref="CreateReport"/>
    internal static void LogError(Exception exception, string? context)
    {
        var message = context == null ? exception.ToString() : $"Failed on \"{context}\": {exception}";
        Log.Error(nameof(ErrorReport), message);
    }

    /// <summary>Creates the text to copy, which the issue bot reads. The exception and the version are in a code block.</summary>
    /// <param name="exception">The exception to report.</param>
    /// <param name="context">What was being done when the exception happened, such as a file path.</param>
    public static string CreateReport(Exception exception, string? context)
    {
        var report = new StringBuilder(512);
        report.AppendLine("```");

        if (context != null)
        {
            report.Append("Context: ");
            report.AppendLine(context);
            report.AppendLine();
        }

        report.AppendLine(GetDetails(exception));
        report.AppendLine("```");
        return report.ToString();
    }

    /// <summary>Formats an exception with all lines of the report, as the automation server shows errors.</summary>
    /// <inheritdoc cref="CreateReport"/>
    public static string FormatForAutomation(Exception exception, string? context = null)
        => $"{GetHeading(exception)}: {GetText(exception, context)}{Environment.NewLine}{CreateReport(exception, context)}";

    /// <summary>Gets the exception with the stack, followed by a line with the version and the system.</summary>
    public static string GetDetails(Exception exception)
    {
        var output = new StringBuilder(512);
        output.AppendLine(exception.ToString());

        if (exception.Data[AnimationGraph.ExceptionDataKey] is string graphState)
        {
            output.AppendLine();
            output.AppendLine(AnimationGraph.ExceptionDataKey + ":");
            output.Append(graphState);
        }

        output.AppendLine();
        output.Append("S2V ");
        output.Append(DescribeSystem(AppInfo.ReportVersion));
        return output.ToString();
    }

    /// <summary>Gets a line with a version of the app, the system and the graphics card with its driver.</summary>
    public static string DescribeSystem(string version)
    {
        var output = new StringBuilder(192);
        output.Append(version);
        output.Append(CultureInfo.InvariantCulture, $" on {RuntimeInformation.OSDescription} ({RuntimeInformation.OSArchitecture})");

        if (GLEnvironment.GpuRendererAndDriver != null)
        {
            output.Append(CultureInfo.InvariantCulture, $" ({GLEnvironment.GpuRendererAndDriver})");
        }

        return output.ToString();
    }

    /// <summary>Gets the text below the heading of the dialog and the box.</summary>
    private static string GetText(Exception exception, string? context)
    {
        var message = GetMessage(exception);
        return context == null ? message : $"{message}{Environment.NewLine}{context}";
    }

    /// <summary>Gets the message of the exception that says what went wrong.</summary>
    public static string GetMessage(Exception exception)
    {
        // The message of this exception only names the type, and not what went wrong
        while (exception is TypeInitializationException { InnerException: { } cause })
        {
            exception = cause;
        }

        return exception.Message;
    }

    public static string GetHeading(Exception exception)
    {
        // These are mostly thrown for versions and types the parsers do not know yet, which a game update can introduce
        var mayBeNewerFormat = exception is UnexpectedMagicException or NotImplementedException or NotSupportedException;

        return mayBeNewerFormat ? NewerFormatHeading : GenericHeading;
    }

    /// <summary>Gets a sentence about the next step, which depends on the last update check. Empty for a local build. Any thread.</summary>
    public static string GetAdvice()
    {
        if (UpdateChecker.NewerBuild is not { } newerBuild)
        {
            return UpdateChecker.Status switch
            {
                UpdateStatus.UpToDate => "You are on the latest build. Report this error with your exact steps.",
                UpdateStatus.Unknown => "Check for updates in the About tab and try the latest dev build before reporting this error.",
                _ => string.Empty,
            };
        }

        var buildText = newerBuild.Text;
        var where = "in the About tab";

        if (newerBuild.Channel == UpdateChannel.Stable)
        {
            buildText = $"version {buildText}";
        }
        else if (Settings.Config.Update.Channel == UpdateChannel.Stable)
        {
            where = "by switching to the Dev update channel in the About tab";
        }

        return $"A newer build ({buildText}) is available {where}. Try it before reporting this error.";
    }
}
