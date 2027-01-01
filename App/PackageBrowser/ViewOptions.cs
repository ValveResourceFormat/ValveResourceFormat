using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.PackageBrowser;

/// <summary>Form of the files in a package. Either a list, or a grid with an order and a size of the icons.</summary>
/// <param name="files">Files that show in the form.</param>
internal sealed class ViewOptions(PackageFiles files)
{
    /// <summary>Turn of the order in a narrow row, after all filters. The form goes after that.</summary>
    private const int SortHideOrder = 10;

    private static readonly string[] ViewNames = ["List", "Grid"];

    private static readonly Icon[] ViewIcons = [AppIcons.Icons["ViewList"], AppIcons.Icons["ViewGrid"]];

    /// <summary>Widths and heights of the icons in the grid, in pixels at 100% scale.</summary>
    private static readonly int[] IconSizes = [24, 64, 128, 192, 256];

    /// <summary>Index in <see cref="IconSizes"/>.</summary>
    private int IconSizeIndex = Settings.Config.PackageGridSize;

    /// <summary>Whether the files show as a grid of icons, and not as a list.</summary>
    public bool ShowsGrid { get; private set; } = Settings.Config.PackageGridView != 0;

    /// <summary>Width and height of the icons in the grid, in pixels at 100% scale.</summary>
    public int IconSize => IconSizes[IconSizeIndex];

    private Action<Ui> BuildSizeMenu => field ??= BuildSizeSlider;

    /// <summary>Builds the controls at the end of the row above the files.</summary>
    public void Build(Ui ui)
    {
        if (ShowsGrid)
        {
            ui.NextHideOrder(SortHideOrder);

            using (ui.Row())
            {
                BuildSorting(ui);
            }
        }

        ui.NextHideOrder(SortHideOrder + 1);

        using (ui.Row())
        {
            var view = ShowsGrid ? 1 : 0;

            if (ui.RadioButtons("View", ref view, ViewNames, ViewIcons))
            {
                SetView(view);
            }

            using (ui.Disable(!ShowsGrid))
            {
                ui.PopoverArrow("Thumbnail size", BuildSizeMenu);
            }
        }
    }

    /// <summary>Builds the controls for the order of the grid, which has no headers.</summary>
    private void BuildSorting(Ui ui)
    {
        var column = files.SortIndex;

        if (ui.Dropdown("Sort by", ref column, files.SortTitles, isFlat: true))
        {
            files.SortBy(column);
        }

        var direction = files.WantedIsDescending ? "Descending" : "Ascending";
        var icon = files.WantedIsDescending ? "SortDown" : "SortUp";

        if (ui.IconButton(direction, AppIcons.Icons[icon], isFlat: true))
        {
            files.TurnAround();
        }
    }

    private void BuildSizeSlider(Ui ui)
    {
        var size = (float)IconSizeIndex;

        if (ui.Slider("Thumbnail size", ref size, 0, IconSizes.Length - 1, step: 1, hasTicks: true))
        {
            SetIconSize((int)size);
        }
    }

    /// <param name="view">Index in <see cref="ViewNames"/>.</param>
    private void SetView(int view)
    {
        ShowsGrid = view == 1;
        Settings.Change(config => config with { PackageGridView = view });
    }

    /// <summary>Changes the size of the icons in the grid.</summary>
    /// <param name="steps">Number of sizes to go up, negative for down.</param>
    public void Zoom(int steps) => SetIconSize(IconSizeIndex + steps);

    /// <param name="index">Index in <see cref="IconSizes"/>. The closest one counts when there is none.</param>
    private void SetIconSize(int index)
    {
        var size = Math.Clamp(index, 0, IconSizes.Length - 1);
        IconSizeIndex = size;
        Settings.Change(config => config with { PackageGridSize = size });
    }
}
