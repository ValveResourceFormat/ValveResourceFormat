using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Main;

/// <summary>Errors of an <see cref="AppTask"/> as the rows of a table, in the order of arrival until the user sorts them.</summary>
internal sealed class AppTaskErrorRows : TableRows<AppTaskError>
{
    private static readonly TimeSpan UpdateInterval = TimeSpan.FromMilliseconds(500);

    private static readonly TableColumn<AppTaskError>[] Columns =
    [
        new("File", static (error, ref text) => text.AppendLiteral(error.File ?? string.Empty)),
        new("Error", static (error, ref text) => text.AppendLiteral(error.Message)),
    ];

    private readonly List<AppTaskError> Errors;

    /// <summary>Number of errors that show, or will show once they are sorted.</summary>
    private int ShownCount;

    /// <summary>Time from which <see cref="Update"/> shows newer errors.</summary>
    private TimeSpan NextUpdate;

    /// <param name="app">App that sorts the rows.</param>
    /// <param name="errors">Errors of the task, which only grow.</param>
    public AppTaskErrorRows(Application app, List<AppTaskError> errors) : base(app.Jobs, Columns)
    {
        Errors = errors;
    }

    /// <summary>Shows the errors that have arrived since the last call, at most twice a second. Call in each build.</summary>
    public void Update(Ui ui)
    {
        if (ShownCount == Errors.Count || !Sorted.IsCompleted)
        {
            return;
        }

        if (ui.Time < NextUpdate)
        {
            ui.WakeAt(NextUpdate);
            return;
        }

        NextUpdate = ui.Time + UpdateInterval;
        ShownCount = Errors.Count;
        Set([.. Errors], RowScrolling.None);
    }
}
