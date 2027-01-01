#if DEBUG
using System.Linq;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Shell;

/// <summary>Grids of icons with a name.</summary>
internal sealed class GalleryGrids : GalleryPage
{
    private sealed class NameRows : TableRows<string>
    {
        private static readonly TableColumn<string>[] Columns = [new("Name", static (item, ref text) => text.AppendLiteral(item))];

        /// <param name="jobs">Owner of the background work of the tab.</param>
        /// <param name="names">Name of each item, all different.</param>
        public NameRows(JobOwner jobs, string[] names) : base(jobs, Columns)
        {
            Show(names);
        }

        protected override Icon GetItemIcon(string item) => AppIcons.Icons["File"];
    }

    private static readonly string[] Names =
    [
        "a",
        "short.txt",
        "a name with spaces on two lines.txt",
        "a name with so many spaces that two lines are not enough for all of the words.txt",
        "a_name_without_any_space_that_is_cut_at_the_end_of_the_second_line.vmdl_c",
        "\u4e2d\u6587\u6587\u4ef6\u540d\u79f0.txt",
        "..",
    ];

    /// <summary>Height of a grid in a section, in pixels at 100% scale.</summary>
    private const int GridHeight = 2 * ListHeight;

    private const int SliderWidth = 110;

    private readonly NameRows Rows;
    private readonly NameRows ManyRows;
    private readonly NameRows DisabledRows;
    private readonly NameRows NarrowRows;
    private readonly NameRows NoRows;

    private float IconSize = 64;

    public GalleryGrids(Tab tab) : base(tab, "Grids")
    {
        Rows = new NameRows(tab.Jobs, Names);
        ManyRows = new NameRows(tab.Jobs, [.. Enumerable.Range(1, 1000).Select(static number => $"Item {number}")]);
        DisabledRows = new NameRows(tab.Jobs, Names);
        NarrowRows = new NameRows(tab.Jobs, Names);
        NoRows = new NameRows(tab.Jobs, []);
    }

    protected override void Build(Ui ui)
    {
        ui.NextMaxWidth(SliderWidth);
        ui.Slider("Icon size", ref IconSize, 32, 128, step: 32, hasTicks: true);

        BuildGrid(ui, "Few items", Rows);
        BuildGrid(ui, "Many items", ManyRows);

        using (ui.Disable(true))
        {
            BuildGrid(ui, "Disabled items", DisabledRows);
        }

        BuildGrid(ui, "Grid for one item in a line", NarrowRows, GalleryState.Width);
        BuildGrid(ui, "Grid without items", NoRows);
    }

    private void BuildGrid(Ui ui, string title, NameRows rows, int width = int.MaxValue)
    {
        using (ui.Item(title))
        using (ui.Group(title))
        {
            ui.NextMaxWidth(width);

            using (ui.Area(GridHeight))
            {
                ui.Grid(title, rows, (int)IconSize, out var zoomSteps);

                if (zoomSteps != 0)
                {
                    IconSize = Math.Clamp(IconSize + 32 * zoomSteps, 32, 128);
                }
            }
        }
    }
}
#endif
