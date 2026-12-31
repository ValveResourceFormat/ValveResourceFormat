using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.App.Main;

/// <summary>Error of an <see cref="AppTask"/>, with a button that copies the report.</summary>
/// <param name="app">App that copies the report.</param>
/// <param name="error">Error to show.</param>
/// <param name="file">Path of the file that failed, or null without one.</param>
/// <param name="reportedFile">Path of the file for the report, or null without one.</param>
internal sealed class AppTaskError(Application app, Exception error, string? file, string? reportedFile)
{
    public string? File => file;

    public string Message { get; } = ErrorReport.GetMessage(error);

    public CopyButton CopyReport { get; } = new(app, app.Jobs, "Copy to clipboard", null, () => ErrorReport.CreateReport(error, reportedFile));
}
