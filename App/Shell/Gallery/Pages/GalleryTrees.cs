#if DEBUG
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Shell;

/// <summary>Trees.</summary>
internal sealed class GalleryTrees(Tab tab) : GalleryPage(tab, "Trees")
{
    private readonly NumberTreeRows Rows = new();

    private readonly NumberTreeRows DisabledRows = new();

    private readonly PathTreeRows PathRows = new(["game/folder with a long name/pak01_dir.vpk", "game/maps/map.vpk"]);

    private readonly PathTreeRows NoRows = new([]);

    /// <summary>Action and item of the last result.</summary>
    private string LastResult = "No row used yet";

    protected override void Build(Ui ui)
    {
        using (ui.Group("Tree with folders"))
        {
            using (ui.Area(ListHeight))
            {
                var result = ui.Tree("Tree", Rows);

                if (result.Action != RowAction.None)
                {
                    LastResult = $"{result.Action}: {result.Item}";
                }
            }

            ui.Label(LastResult);
        }

        using (ui.Group("Disabled tree"))
        using (ui.Disable(true))
        using (ui.Area(ListHeight))
        {
            ui.Tree("Disabled tree", DisabledRows);
        }

        using (ui.Group("Narrow tree with the background of a list"))
        {
            ui.NextMaxWidth(GalleryState.Width);

            using (ui.Area(ListHeight))
            {
                ui.Tree("Paths", PathRows, isSoft: true);
            }
        }

        using (ui.Group("Tree without rows"))
        using (ui.Area(ListHeight))
        {
            ui.Tree("Empty tree", NoRows, isSoft: true);
        }
    }
}
#endif
