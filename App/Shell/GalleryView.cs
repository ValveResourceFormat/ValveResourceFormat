#if DEBUG
using System.Threading.Tasks;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Shell;

/// <summary>Tab with the <see cref="Gallery"/>, and all viewers of the main window beside it.</summary>
internal sealed class GalleryView : View
{
    /// <summary>Argument that opens the tab at the start.</summary>
    private const string Switch = "--gallery";

    private readonly AppWindow Window;
    private readonly ColorView Viewer;

    /// <summary>Callback that builds the controls to the left of the viewers, or null for none.</summary>
    public Action<Ui>? BuildPage { get; set; } = Gallery.Build;

    private GalleryView(Tab tab) : base(tab)
    {
        Window = tab.App.Windows[0];
        Viewer = ColorView.Open(tab.App, Window);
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
        => app.ActiveTabs.Add(new Tab(app, "Gallery", "Gallery", AppIcons.ForExtension(""), static (tab, _) => Task.FromResult<View>(new GalleryView(tab))));

    public override void Build(Ui ui)
    {
        using (ui.Row())
        {
            BuildPage?.Invoke(ui);

            foreach (var pictures in Window.Pictures)
            {
                using (ui.Item(pictures))
                {
                    ui.Viewport("Viewer", pictures);
                }
            }
        }
    }

    public override async ValueTask DisposeAsync()
    {
        await Viewer.CloseAsync();
        await base.DisposeAsync();
    }
}
#endif
