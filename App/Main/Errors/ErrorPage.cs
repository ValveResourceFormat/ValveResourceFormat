using ValveResourceFormat.App.Files;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Main;

/// <summary>Content of a tab that failed, with the error and buttons to report it.</summary>
/// <param name="app">App that opens the browser and copies the report.</param>
/// <param name="jobs">Owner of the background work of the tab.</param>
/// <param name="error">Error of the tab.</param>
/// <param name="path">Path of the file, or null for a tab without one.</param>
/// <param name="context">Text to show and copy in place of the path, such as a row and the path, or null.</param>
internal sealed class ErrorPage(Application app, JobOwner jobs, Exception error, string? path, string? context = null)
{
    /// <summary>Largest width of the page, in pixels at 100% scale.</summary>
    public const int LargestWidth = 900;

    /// <summary>Width and height of the icon, in pixels at 100% scale.</summary>
    private const int IconSize = 32;

    private readonly string Heading = ErrorReport.GetHeading(error);
    private readonly string Advice = ErrorReport.GetAdvice();
    private readonly string Message = ErrorReport.GetMessage(error);
    private readonly string Details = ErrorReport.GetDetails(error);

    private readonly CopyButton CopyReport = new(app, jobs, "Copy to clipboard", null, () => ErrorReport.CreateReport(error, context ?? path));

    public void Build(Ui ui)
    {
        using (ui.Scroll("Error report", isCentered: true))
        {
            ui.NextMaxWidth(LargestWidth);

            using (ui.Column(hasLargeSpacing: true))
            {
                BuildSummary(ui);
                BuildButtons(ui);
                ui.CodeBox(Details);
            }
        }
    }

    private void BuildSummary(Ui ui)
    {
        using (ui.Row(hasSpacing: true))
        {
            ui.Icon(AppIcons.Icons["DialogError"], IconSize);
            ui.Label(Heading, TextSize.Heading, wraps: true, isBold: true);
        }

        if (Advice.Length > 0)
        {
            ui.Label(Advice, wraps: true);
        }

        using (ui.Column())
        {
            ui.Label(Message, wraps: true);

            if ((context ?? path) is { } source)
            {
                ui.Label(source, wraps: true, isSoft: true);
            }
        }
    }

    private void BuildButtons(Ui ui)
    {
        using (ui.Row(wraps: true, hasSpacing: true))
        {
            if (ui.Button("Report issue"))
            {
                Links.OpenUrl(app, ErrorReport.CreateIssueUrl(error, path));
            }

            // Skip the first button, because Enter right after the error must not open the browser
            ui.NextIsMain();
            CopyReport.Build(ui);
        }
    }
}
