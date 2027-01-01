#if DEBUG
using System.IO;
using System.Threading.Tasks;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Shell;

/// <summary>Dialogs that ask for something, and a context menu with all kinds of items.</summary>
internal sealed class GalleryMenus(Tab tab) : GalleryPage(tab, "Menus and dialogs")
{
    /// <summary>Number of lines that make a dialog higher than the window.</summary>
    private const int ManyLines = 60;

    private static readonly FileType[] FileTypes =
    [
        new("Text file (*.txt)", "txt"),
        new("Log file (*.log)", "log"),
        FileType.All,
    ];

    private readonly PathTreeRows MenuRows = new(["A right click opens the menu of a row", "game/maps/map.vpk"], hasMenus: true);

    /// <summary>Text about the last chosen item.</summary>
    private string LastItem = "No item chosen yet";

    /// <summary>Answer of the last dialog.</summary>
    private string Answer = "No answer yet";

    protected override void Build(Ui ui)
    {
        using (ui.Group("Dialogs"))
        {
            using (ui.Row(wraps: true, hasSpacing: true))
            {
                BuildDialogs(ui);
            }

            ui.Label(Answer);
        }

        using (ui.Group("Context menu"))
        {
            ui.Label(LastItem);

            using (ui.Area(ListHeight / 2))
            {
                if (ui.Tree("Rows with a menu", MenuRows).Menu is { } menu)
                {
                    BuildMenu(ui, menu.Item);
                }
            }
        }
    }

    private void BuildMenu(Ui ui, string row)
    {
        using (ui.ContextMenu())
        {
            if (ui.MenuItem("Item"))
            {
                LastItem = $"Item of {row}";
            }

            if (ui.MenuItem("Item with an icon and a key", AppIcons.Icons["CopyName"], new(Key.C, Ctrl: true)))
            {
                LastItem = $"Item with an icon of {row}";
            }

            using (ui.Disable(true))
            {
                ui.MenuItem("Disabled item", AppIcons.Icons["Decompile"]);
            }

            ui.MenuSeparator();

            if (ui.MenuItem("Item below a line with a text that is long"))
            {
                LastItem = $"Long item of {row}";
            }
        }
    }

    private void BuildDialogs(Ui ui)
    {
        if (ui.Button("Open dialog"))
        {
            Tab.Jobs.Start("Dialog", job => AskAsync(job, lines: 0));
        }

        if (ui.Button("Open high dialog"))
        {
            Tab.Jobs.Start("Dialog", job => AskAsync(job, ManyLines));
        }

        if (ui.Button("Ask for a name"))
        {
            Tab.Jobs.Start("Name", AskForNameAsync);
        }

        if (ui.Button("Choose output types"))
        {
            Tab.Jobs.Start("Output types", AskForTypesAsync);
        }

        if (ui.Button("Save file"))
        {
            Tab.Jobs.Start("Save file", SaveAsync);
        }
    }

    private async Task AskAsync(Job job, int lines)
    {
        var text = await new GalleryDialog(lines).Ask(Tab.App.Windows[0].Content, job);
        Answer = text ?? "Cancelled";
    }

    private async Task AskForNameAsync(Job job)
    {
        var name = await new PromptForm("Name of the file", "Rename", "inferno_brick_01.vmat_c").Ask(Tab.App.Windows[0].Content, job);
        Answer = name ?? "Cancelled";
    }

    private async Task AskForTypesAsync(Job job)
    {
        OutputType[] types = [new("vmdl_c", 12, ["vmdl", "glb"], isExported: true), new("txt", 1, [], isExported: false)];
        var isAnswered = await new OutputTypesDialog(types).Ask(Tab.App.Windows[0].Content, job) == true;
        Answer = isAnswered ? $"Export as {types[0].Output ?? "nothing"}" : "Cancelled";
    }

    /// <summary>Saves the name of the chosen type into the chosen file.</summary>
    private async Task SaveAsync(Job job)
    {
        if (await AppFileDialogs.SaveFile(Tab.App, job, "Choose where to save the file", "example.txt", FileTypes) is { } file)
        {
            await job.Run(() => File.WriteAllText(file.Path, file.Type.Name));
            Answer = file.Path;
        }
    }
}
#endif
