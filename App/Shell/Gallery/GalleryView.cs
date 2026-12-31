#if DEBUG
using System.Drawing;
using System.Threading.Tasks;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Shell;

/// <summary>Tab with the <see cref="Gallery"/>, and each open <see cref="ColorView"/> beside it.</summary>
internal sealed class GalleryView : View
{
    /// <summary>Argument that opens the tab at the start.</summary>
    private const string Switch = "--gallery";

    /// <summary>Largest width of a viewer beside the controls, in pixels at 100% scale.</summary>
    private const int ViewerWidth = 12;

    /// <summary>Largest width of the button with <see cref="Color"/>, in pixels at 100% scale.</summary>
    private const int ColorWidth = 80;

    private readonly AppWindow Window;
    private readonly ColorView Viewer;
    private readonly GalleryTasks Tasks;

    /// <summary>Whether the buttons of <see cref="Tasks"/> show, which leave little space in a small window.</summary>
    private bool ShowsTasks;

    /// <summary>Answer of the last dialog.</summary>
    private string Answer = "No answer yet";

    /// <summary>Color of the color picker.</summary>
    private Color Color = Color.FromArgb(0x33, 0x66, 0xCC);

    /// <summary>Callback that builds the controls to the left of the viewers, or null for none.</summary>
    public Action<Ui>? BuildPage { get; set; } = Gallery.Build;

    private GalleryView(Tab tab) : base(tab)
    {
        Window = tab.App.Windows[0];
        Viewer = ColorView.Open(tab.App, Window);
        Tasks = new GalleryTasks(tab);
    }

    /// <summary>Removes the switch from the arguments, so that it is not opened as a file.</summary>
    /// <returns>Whether the switch was given.</returns>
    public static bool TakeSwitch(ref string[] args)
    {
        var count = args.Length;
        args = Array.FindAll(args, static arg => arg != Switch);
        return args.Length < count;
    }

    public static void Open(Application app)
    {
        var tab = new Tab(app, "Gallery", AppIcons.ForExtension(""), static (tab, _) => Task.FromResult<View>(new GalleryView(tab)));
        app.ActiveTabs.Add(tab);

        // The files of the command line can cover the tab before the first frame
        tab.Load();
    }

    public override void Build(Ui ui)
    {
        using (ui.Bar("Dialogs and tasks"))
        {
            BuildDialogButtons(ui);

            if (ShowsTasks)
            {
                Tasks.Build(ui);
            }
        }

        using (ui.Row())
        {
            BuildPage?.Invoke(ui);

            foreach (var view in ColorView.All)
            {
                using (ui.Item(view))
                {
                    if (BuildPage != null)
                    {
                        ui.NextMaxWidth(ViewerWidth);
                    }

                    ui.Viewport("Viewer", view.Viewer.Pictures);
                }
            }
        }
    }

    private void BuildDialogButtons(Ui ui)
    {
        using (ui.Row(wraps: true, hasSpacing: true))
        {
            if (ui.Button("Open dialog"))
            {
                Tab.Jobs.Start("Dialog", job => AskAsync(job, lines: 0));
            }

            if (ui.Button("Open high dialog"))
            {
                Tab.Jobs.Start("Dialog", job => AskAsync(job, lines: 60));
            }

            if (ui.Button("Open viewer"))
            {
                GalleryViewerView.Open(Tab.App);
            }

            ui.Label(Answer);

            ui.NextMaxWidth(ColorWidth);

            if (ui.ColorButton("Open color picker", Color))
            {
                Tab.Jobs.Start("Color picker", PickColorAsync);
            }

            ui.FoldButton("Messages and tasks", ref ShowsTasks);
        }
    }

    private async Task PickColorAsync(Job job)
        => await new ColorPickerDialog(Tab.App, Window, Color, color => Color = color).Ask(Window.Content, job);

    private async Task AskAsync(Job job, int lines)
    {
        var text = await new GalleryDialog(lines).Ask(Window.Content, job);
        Answer = text ?? "Cancelled";
    }

    public override async ValueTask DisposeAsync()
    {
        await Viewer.CloseAsync();
        await base.DisposeAsync();
    }
}
#endif
