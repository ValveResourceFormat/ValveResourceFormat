#if DEBUG
using System.Threading.Tasks;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Shell;

/// <summary>Tab with all shared controls in all states, a page for each kind, and each open <see cref="ColorView"/> beside them.</summary>
internal sealed class GalleryView : View
{
    /// <summary>Argument that opens the tab at the start.</summary>
    private const string Switch = "--gallery";

    /// <summary>Largest width of a viewer beside the pages, in pixels at 100% scale.</summary>
    private const int ViewerWidth = 12;

    /// <summary>Smallest width of a page in pixels at 100% scale, for which the list of pages shrinks.</summary>
    public const int SmallestPageWidth = 250;

    /// <summary>Smallest width of the list of pages in pixels at 100% scale, for the smallest window.</summary>
    private const int SmallestListWidth = 44;

    private readonly ColorView Viewer;
    private readonly GalleryPages Pages;

    /// <summary>Width of the list of pages in pixels at 100% scale.</summary>
    private float ListWidth = 160;

    /// <summary>Callback that builds the content to the left of the viewers, or null for none. <see cref="ShowPage"/> brings the pages back.</summary>
    public Action<Ui>? BuildPage { get; set; }

    private GalleryView(Tab tab) : base(tab)
    {
        Viewer = ColorView.Open(tab.App, tab.App.Windows[0]);
        Pages = new GalleryPages(tab);
        BuildPage = BuildPages;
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
        app.OpenPage(tab, app.ActiveTabs);
    }

    /// <summary>Shows the page with a title from the list.</summary>
    public void ShowPage(string title)
    {
        Pages.Show(title);
        BuildPage = BuildPages;
    }

    public override void Build(Ui ui)
    {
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

    private void BuildPages(Ui ui)
    {
        using (ui.Split(SmallestPageWidth))
        {
            using (ui.Panel("Pages", ref ListWidth, SmallestListWidth))
            {
                ui.NextIsMain();
                ui.Tree("Pages", Pages, isSoft: true);
            }

            using (ui.SplitRest())
            {
                ui.BuildPage(Pages.Shown.Page);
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
