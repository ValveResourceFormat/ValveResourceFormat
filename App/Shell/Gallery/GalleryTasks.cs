#if DEBUG
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Shell;

/// <summary>Buttons of the <see cref="GalleryView"/> that open message boxes and the dialog to save a file, and start tasks.</summary>
internal sealed class GalleryTasks(Tab tab)
{
    private const string LongPath = @"C:\Users\Somebody\Documents\A folder with a long name\decompiled\content\maps\prefabs\de_overpass\de_overpass_environment.vmap";
    private const string LongMessage = "This text wraps, because it is longer than a line of the dialog. It names materials/de_inferno/brick/inferno_brick_01.vmat_c too.";

    private static readonly TimeSpan StepTime = TimeSpan.FromMilliseconds(100);

    private static readonly FileType[] FileTypes =
    [
        new("Text file (*.txt)", "txt"),
        new("Log file (*.log)", "log"),
        FileType.All,
    ];

    /// <summary>Answer of the last question.</summary>
    private string Answer = "No answer yet";

    private Application App => tab.App;

    public void Build(Ui ui)
    {
        using (ui.Row(wraps: true, hasSpacing: true))
        {
            BuildBoxes(ui);
        }

        using (ui.Row(wraps: true, hasSpacing: true))
        {
            BuildTasks(ui);
        }
    }

    private void BuildBoxes(Ui ui)
    {
        if (ui.Button("Info"))
        {
            Show(new MessageDialog(MessageIcon.Info, "Info", "One line"));
        }

        if (ui.Button("Warning"))
        {
            Show(new MessageDialog(MessageIcon.Warning, "Warning", LongMessage));
        }

        if (ui.Button("Error"))
        {
            Show(new MessageDialog(MessageIcon.Error, "Error", $"First line\n{LongMessage}"));
        }

        if (ui.Button("Question"))
        {
            Show(new ConfirmDialog(MessageIcon.Question, "Question", "Do you want to open 12 files?", "Open", isDestructive: false));
        }

        if (ui.Button("Destructive question"))
        {
            Show(new ConfirmDialog(MessageIcon.Warning, "Destructive question", "Do you want to replace the file?", "Replace", isDestructive: true));
        }

        ui.Label(Answer);
    }

    private void Show(Dialog<bool?> dialog) => tab.Jobs.Start("Show message", async job =>
    {
        var answer = await dialog.Ask(App.Windows[0].Content, job);
        Answer = answer == true ? "Agreed" : "Cancelled";
    });

    private void BuildTasks(Ui ui)
    {
        if (ui.Button("Save file"))
        {
            tab.Jobs.Start("Save file", SaveAsync);
        }

        if (ui.Button("Task that counts"))
        {
            App.StartTask("Extracting files…", LongPath, tab.Context, static (task, job) => CountAsync(task, job, stepCount: 100));
        }

        if (ui.Button("Task without an end"))
        {
            App.StartTask("Extracting files…", @"C:\model.glb", tab.Context, static async (task, job) =>
            {
                task.Progress.Report(@"Extracting models/chicken/chicken.vmdl_c to ""model.glb""");
                await job.Delay(StepTime * 100);
            });
        }

        if (ui.Button("Task with failed files"))
        {
            App.StartTask("Extracting files…", @"C:\Folder", tab.Context, static async (task, job) =>
            {
                await CountAsync(task, job, stepCount: 20);
                task.AddError(new InvalidDataException("The file is damaged"), "materials/example.vmat_c");
                task.AddError(new InvalidDataException(LongMessage), "models/a_folder_with_a_long_name/another_folder/example.vmdl_c");
            });
        }

        if (ui.Button("Task that fails"))
        {
            App.StartTask("Extracting files…", LongPath, tab.Context, static async (task, job) =>
            {
                await CountAsync(task, job, stepCount: 20);
                throw new InvalidDataException(LongMessage);
            });
        }

        if (ui.Button("Task that stops late"))
        {
            // The thread doesn't look at the token
            App.StartTask("Extracting files…", @"C:\map.vmap", tab.Context, static (_, job) => job.RunLong(static () => Thread.Sleep(StepTime * 100)));
        }

        if (ui.Button("Task without cancel"))
        {
            App.StartTask("Compiling shaders…", path: null, tab.Context, static (task, job) => CountAsync(task, job, stepCount: 50), canCancel: false);
        }
    }

    private static async Task CountAsync(AppTask task, Job job, int stepCount)
    {
        task.Progress.SetTotal(stepCount);

        for (var i = 0; i < stepCount; i++)
        {
            task.Progress.Report($"+ materials/models/chicken/a_folder_with_a_long_name/another_folder_with_a_long_name/chicken_color_{i}.png");
            await job.Delay(StepTime);
            task.Progress.SetValue(i + 1);
        }
    }

    private async Task SaveAsync(Job job)
    {
        if (await AppFileDialogs.SaveFile(App, job, "Choose where to save the file", "example.txt", FileTypes) is not { } file)
        {
            return;
        }

        App.StartTask("Extracting files…", file.Path, tab.Context, async (task, taskJob) =>
        {
            await CountAsync(task, taskJob, stepCount: 20);
            await taskJob.Run(() => File.WriteAllText(file.Path, file.Type.Name));
        });
    }
}
#endif
