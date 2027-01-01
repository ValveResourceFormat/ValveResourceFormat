#if DEBUG
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.App.Shell;

/// <summary>Message boxes, tasks that outlive a tab, and the progress of work.</summary>
internal sealed class GalleryTasks(Tab tab) : GalleryPage(tab, "Tasks and messages")
{
    private const string LongPath = @"C:\Users\Somebody\Documents\A folder with a long name\decompiled\content\maps\prefabs\de_overpass\de_overpass_environment.vmap";
    private const string LongMessage = "This text wraps, because it is longer than a line of the dialog. It names materials/de_inferno/brick/inferno_brick_01.vmat_c too.";

    private static readonly TimeSpan StepTime = TimeSpan.FromMilliseconds(100);

    /// <summary>Time that the samples of a load have run, after which they show at once.</summary>
    private static readonly TimeSpan LoadTime = TimeSpan.FromSeconds(10);

    /// <summary>Answer of the last question.</summary>
    private string Answer = "No answer yet";

    private Application App => Tab.App;

    protected override void Build(Ui ui)
    {
        using (ui.Group("Message boxes"))
        {
            using (ui.Row(wraps: true, hasSpacing: true))
            {
                BuildBoxes(ui);
            }

            ui.Label(Answer);
        }

        using (ui.Group("Tasks"))
        using (ui.Row(wraps: true, hasSpacing: true))
        {
            BuildTasks(ui);
        }

        using (ui.Group("Progress bars"))
        {
            BuildProgressBars(ui);
        }

        using (ui.Group("Work in a tab"))
        {
            BuildWork(ui);
        }

        using (ui.Group("Content that loads"))
        {
            BuildLoads(ui);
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
    }

    private void Show(Dialog<bool?> dialog) => Tab.Jobs.Start("Show message", async job =>
    {
        var answer = await dialog.Ask(App.Windows[0].Content, job);
        Answer = answer == true ? "Agreed" : "Cancelled";
    });

    private void BuildTasks(Ui ui)
    {
        if (ui.Button("Task that counts"))
        {
            App.StartTask("Extracting files…", LongPath, Tab.Context, static (task, job) => CountAsync(task, job, stepCount: 100));
        }

        if (ui.Button("Task without an end"))
        {
            App.StartTask("Extracting files…", @"C:\model.glb", Tab.Context, static async (task, job) =>
            {
                task.Progress.Report(@"Extracting models/chicken/chicken.vmdl_c to ""model.glb""");
                await job.Delay(StepTime * 100);
            });
        }

        if (ui.Button("Task with failed files"))
        {
            App.StartTask("Extracting files…", @"C:\Folder", Tab.Context, static async (task, job) =>
            {
                await CountAsync(task, job, stepCount: 20);
                task.AddError(new InvalidDataException("The file is damaged"), "materials/example.vmat_c");
                task.AddError(new InvalidDataException(LongMessage), "models/a_folder_with_a_long_name/another_folder/example.vmdl_c");
            });
        }

        if (ui.Button("Task with many failed files"))
        {
            App.StartTask("Extracting files…", @"C:\Folder", Tab.Context, static (task, job) => FailAsync(task, job, fileCount: 20_000));
        }

        if (ui.Button("Task that fails"))
        {
            App.StartTask("Extracting files…", LongPath, Tab.Context, static async (task, job) =>
            {
                await CountAsync(task, job, stepCount: 20);
                throw new InvalidDataException(LongMessage);
            });
        }

        if (ui.Button("Task that stops late"))
        {
            // The thread doesn't look at the token
            App.StartTask("Extracting files…", @"C:\map.vmap", Tab.Context, static (_, job) => job.RunLong(static () => Thread.Sleep(StepTime * 100)));
        }

        if (ui.Button("Task without cancel"))
        {
            App.StartTask("Compiling shaders…", path: null, Tab.Context, static (task, job) => CountAsync(task, job, stepCount: 50), canCancel: false);
        }
    }

    private static void BuildProgressBars(Ui ui)
    {
        // In the box of a task, because the free part of a bar has the color of the page
        using (ui.Area(ListHeight))
        using (ui.Stack())
        using (ui.Cover("Bars"))
        {
            BuildProgressBar(ui, "Empty", 0);
            BuildProgressBar(ui, "Less than half", 0.4f);
            BuildProgressBar(ui, "Full", 1);
            BuildProgressBar(ui, "Without an end", null);
        }
    }

    private static void BuildProgressBar(Ui ui, string name, float? part)
    {
        using (ui.Item(name))
        using (ui.Column(name))
        {
            ui.ProgressBar(name, part);
        }
    }

    private void BuildWork(Ui ui)
    {
        if (ui.Button("Work that covers the tab"))
        {
            Tab.Jobs.Start("Cover the tab", CoverAsync);
        }

        using (ui.Area(ListHeight))
        using (ui.Stack())
        {
            ui.Placeholder("Content of the tab");

            using (ui.Cover("Progress of the work"))
            {
                ui.TaskStatus("Searching file contents… 40%", LongPath, 0.4f, "Step 40");
            }
        }
    }

    private void BuildLoads(Ui ui)
    {
        using (ui.Row(wraps: true, hasSpacing: true))
        {
            if (ui.Button("Tab that loads"))
            {
                Open("Loads", static async job =>
                {
                    job.Status = "Loading models/chicken/chicken.vmdl_c";
                    await job.Delay(StepTime * 50);
                });
            }

            if (ui.Button("Tab that fails"))
            {
                Open("Fails", static _ => throw new InvalidDataException(LongMessage));
            }
        }

        using (ui.Area(ListHeight))
        {
            ui.LoadingPanel(AppIcons.Icons["File"], "chicken.vmdl_c", "Loading models/chicken/chicken.vmdl_c", LoadTime);
        }

        using (ui.Area(ListHeight / 2))
        using (ui.Stack())
        {
            ui.Placeholder("Old content below the bar, until the next one is there");
            ui.LoadingBar(LoadTime);
        }
    }

    /// <summary>Opens a tab, which shows a message once the load has ended.</summary>
    private void Open(string title, Func<Job, Task> load) => App.ActiveTabs.Add(new Tab(App, title, AppIcons.ForExtension(""), async (tab, job) =>
    {
        await load(job);
        return new TextView(tab, new TextDocument(new TextBlock("The load has ended".AsMemory())));
    }));

    private async Task CoverAsync(Job job)
    {
        using var cover = new TabCover(Tab, "Searching file contents…", job);
        cover.Progress.SetTotal(100);

        for (var i = 0; i < 100 && !cover.IsCancelled; i++)
        {
            cover.Progress.Report($"Step {i}");
            cover.Progress.Report(i);
            await job.Delay(StepTime);
        }

        // Work that takes a while to stop
        await job.Delay(StepTime * 10);
    }

    private static async Task CountAsync(AppTask task, Job job, int stepCount)
    {
        task.Progress.SetTotal(stepCount);

        for (var i = 0; i < stepCount; i++)
        {
            task.Progress.Report($"+ materials/models/chicken/a_folder_with_a_long_name/another_folder_with_a_long_name/chicken_color_{i}.png");
            await job.Delay(StepTime);
            task.Progress.Report(i + 1);
        }
    }

    /// <summary>Adds errors from another thread, as fast as an export into a folder without write access.</summary>
    private static Task FailAsync(AppTask task, Job job, int fileCount) => job.RunLong(() =>
    {
        task.Progress.SetTotal(fileCount);

        for (var i = 0; i < fileCount; i++)
        {
            job.Token.ThrowIfCancellationRequested();
            var file = $"models/a_folder_with_a_long_name/example_{i}.vmdl_c";
            task.Progress.Report(file);
            task.AddError(new UnauthorizedAccessException($@"Access to the path 'C:\Folder\{file}' is denied."), file);
            task.Progress.Report(i + 1);
        }
    });
}
#endif
