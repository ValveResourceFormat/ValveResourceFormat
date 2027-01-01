using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Shell;

/// <summary>List of the running and ended tasks of the app, which shows only while there are any.</summary>
internal sealed class TaskStrip(Application app)
{
    /// <summary>Width and height of the icon beside an error, in pixels at 100% scale.</summary>
    private const int ErrorIconSize = 16;

    /// <summary>Number of errors that show with their whole texts. More show as a table, of which only the visible rows are built.</summary>
    private const int LargestErrorCount = 3;

    public void Build(Ui ui)
    {
        if (!HasShownTask(ui))
        {
            return;
        }

        AppTask? closed = null;

        using (ui.TaskStrip("Tasks"))
        {
            foreach (var task in app.Tasks)
            {
                if (task.IsShown(ui) && BuildTask(ui, task))
                {
                    closed = task;
                }
            }
        }

        if (closed != null)
        {
            Close(closed);
        }
    }

    private bool HasShownTask(Ui ui)
    {
        var hasShown = false;

        // Each task has to begin its delay
        foreach (var task in app.Tasks)
        {
            hasShown |= task.IsShown(ui);
        }

        return hasShown;
    }

    private void Close(AppTask task)
    {
        app.Tasks.Remove(task);

        if (app.Tasks.Count == 0)
        {
            // The focus was in the strip, which goes away
            app.ActiveTab.Page.FocusLast();
        }
    }

    /// <summary>Builds the entry of a task.</summary>
    /// <returns>Whether the user closes the entry.</returns>
    private static bool BuildTask(Ui ui, AppTask task)
    {
        var isClosed = false;
        var path = task.Path ?? task.SourcePath;

        if (!task.HasEnded)
        {
            task.Progress.Update(ui);
        }

        // The table stays as high with more errors
        var errorCount = Math.Min(task.Errors.Count, LargestErrorCount + 1);

        using (ui.Item(task))
        using (ui.TaskEntry(task.Path ?? task.Title, errorCount))
        {
            using (ui.Row(hasSpacing: true))
            {
                var step = task.HasEnded ? task.Result : task.Progress.Step;
                ui.TaskStatus(task.Progress.Heading, path, task.Progress.Part, step);

                if (task.HasEnded)
                {
                    isClosed = BuildCloseButton(ui, task);
                }
                else if (task.CanCancel)
                {
                    BuildCancelButton(ui, task);
                }
            }

            if (task.Errors.Count > LargestErrorCount)
            {
                BuildErrorTable(ui, task);
            }
            else
            {
                foreach (var error in task.Errors)
                {
                    BuildError(ui, error, path);
                }
            }
        }

        return isClosed;
    }

    private static void BuildErrorTable(Ui ui, AppTask task)
    {
        task.ErrorRows.Update(ui);

        using (ui.Row(hasSpacing: true))
        {
            ui.Table("Errors", task.ErrorRows);

            var selected = task.ErrorRows.SelectedItem;
            var copied = selected ?? task.Errors[0];

            using (ui.Disable(selected == null))
            {
                copied.CopyReport.Build(ui);
            }
        }
    }

    private static bool BuildCloseButton(Ui ui, AppTask task)
    {
        using (ui.Disable(!task.IsClosable(ui)))
        {
            return ui.Button("Close", movesUnderPointer: true);
        }
    }

    private static void BuildCancelButton(Ui ui, AppTask task)
    {
        var text = task.Job.IsCancelled ? "Cancelling…" : "Cancel";

        using (ui.Disable(task.Job.IsCancelled))
        {
            if (ui.Button(text, movesUnderPointer: true))
            {
                task.Job.Cancel();
            }
        }
    }

    /// <summary>Builds an error with the file, unless the entry shows the same path already.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="error">Error of the task.</param>
    /// <param name="shownPath">Path beside the title of the entry, or null for none.</param>
    private static void BuildError(Ui ui, AppTaskError error, string? shownPath)
    {
        using (ui.Item(error))
        using (ui.Row(hasSpacing: true))
        {
            ui.Icon(AppIcons.Icons["DialogError"], ErrorIconSize);

            using (ui.Column())
            {
                ui.Label(error.Message, wraps: true);

                if (error.File != null && error.File != shownPath)
                {
                    ui.Label(error.File, TextSize.Small, wraps: true, isSoft: true);
                }
            }

            ui.Space();
            error.CopyReport.Build(ui);
        }
    }
}
