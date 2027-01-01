using System.Threading.Tasks;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Main;

/// <summary>Dialog that shows an error with the report, which is folded at first.</summary>
/// <param name="app">App that copies the report.</param>
/// <param name="heading">First line of the dialog.</param>
/// <param name="text">Text below the heading.</param>
/// <param name="report">Report to unfold and to copy.</param>
internal sealed class ErrorDialog(Application app, string heading, string text, string report) : Dialog<bool?>(AppInfo.Name)
{
    // Sizes in pixels at 100% scale
    private const int IconSize = 32;
    private const int FootnoteIconSize = 16;

    // An update check that ends later must not change the open dialog
    private readonly UpdateStatus Status = UpdateChecker.Status;
    private readonly string Advice = ErrorReport.GetAdvice();

    private readonly string Version = $"S2V {AppInfo.DisplayVersion}";

    private bool ShowsReport;

    public override string Message => $"{heading}: {text}";

    public override void Build(Ui ui)
    {
        // Without spacing, which would center the icon beside a long text
        using (ui.Row())
        {
            ui.Icon(AppIcons.Icons["DialogError"], IconSize);

            using (ui.Column(hasSpacing: true))
            {
                ui.Label(heading, TextSize.Large, wraps: true);
                ui.Label(text, wraps: true);

                if (Advice.Length > 0)
                {
                    ui.Label(Advice, wraps: true);
                }
            }
        }

        using (ui.Row(hasSpacing: true))
        {
            ui.Icon(AppIcons.Icons["DialogInfo"], FootnoteIconSize);
            ui.Label(Version, TextSize.Small);
        }

        if (ShowsReport)
        {
            ui.Label(report, TextSize.Small, wraps: true);
        }
    }

    public override void BuildButtons(Ui ui)
    {
        var detailsText = ShowsReport ? "Hide details" : "See details";

        if (ui.Button(detailsText))
        {
            ShowsReport = !ShowsReport;
        }

        ui.Space();
        BuildUpdateButton(ui);

        if (ui.Button("Copy to clipboard"))
        {
            Jobs!.Start("Copy report", CopyAsync);
        }

        if (ui.Button("Close", isDefault: true))
        {
            Close(true);
        }
    }

    /// <summary>Builds the button that reports the error, or the one that leads to a newer build first.</summary>
    private void BuildUpdateButton(Ui ui)
    {
        switch (Status)
        {
            case UpdateStatus.LocalBuild:
                break;

            case UpdateStatus.UpToDate:
                if (ui.Button("Report"))
                {
                    Jobs!.Start("Report", ReportAsync);
                }

                break;

            default:
                if (ui.Button("Check for updates"))
                {
                    Close(true);
                    app.OpenUpdates?.Invoke();
                }

                break;
        }
    }

    /// <summary>Copies the report, opens the guide for reports, and closes the dialog.</summary>
    private async Task ReportAsync(Job job)
    {
        await job.Wait(app.Platform.SetClipboardText(report));
        Links.OpenUrl(app, Links.ReportingGuideUrl);
        Close(true);
    }

    /// <summary>Copies the report, and closes the dialog once the text is on the clipboard.</summary>
    private async Task CopyAsync(Job job)
    {
        await job.Wait(app.Platform.SetClipboardText(report));
        Close(true);
    }
}
