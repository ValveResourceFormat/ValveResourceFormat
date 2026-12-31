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
            app.ActiveTab?.Page.FocusLast();
        }
    }

    /// <summary>Builds the entry of a task.</summary>
    /// <returns>Whether the user closes the entry.</returns>
    private static bool BuildTask(Ui ui, AppTask task)
    {
        var isClosed = false;

        if (!task.HasEnded)
        {
            task.Progress.Update(ui);
        }

        using (ui.Item(task))
        using (ui.TaskEntry(task.Path ?? task.Title))
        {
            using (ui.Row(hasSpacing: true))
            {
                var step = task.HasEnded ? task.Result : task.Progress.Step;
                ui.TaskStatus(task.Progress.Heading, task.Path, task.Progress.Part, step);

                if (task.HasEnded)
                {
                    isClosed = BuildCloseButton(ui, task);
                }
                else if (task.CanCancel)
                {
                    BuildCancelButton(ui, task);
                }
            }

            foreach (var error in task.Errors)
            {
                BuildError(ui, error);
            }
        }

        return isClosed;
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

    private static void BuildError(Ui ui, AppTaskError error)
    {
        using (ui.Item(error))
        using (ui.Row(hasSpacing: true))
        {
            ui.Icon(AppIcons.Icons["DialogError"], ErrorIconSize);

            using (ui.Column())
            {
                ui.Label(error.Message, wraps: true);

                if (error.File != null)
                {
                    ui.Label(error.File, TextSize.Small, wraps: true, isSoft: true);
                }
            }

            ui.Space();
            error.CopyReport.Build(ui);
        }
    }
}
