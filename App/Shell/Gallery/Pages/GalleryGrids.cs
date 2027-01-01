#if DEBUG
using System.Drawing;
using System.Linq;
using SkiaSharp;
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

    /// <summary>Discs with a soft edge, which are images in place of icons.</summary>
    private sealed class DiscRows : TableRows<Color>
    {
        private static readonly TableColumn<Color>[] Columns = [new("Color", static (item, ref text) => text.AppendLiteral(item.Name))];

        private readonly Dictionary<Color, Image> Images = [];

        /// <summary>Width and height of the images in pixels.</summary>
        private int Size;

        /// <param name="jobs">Owner of the background work of the tab.</param>
        /// <param name="colors">Color in the middle of each disc.</param>
        /// <param name="selected">Colors whose items are selected.</param>
        public DiscRows(JobOwner jobs, Color[] colors, Color[] selected) : base(jobs, Columns)
        {
            Set(colors, isAtOnce: true);
            Select(selected);
        }

        /// <summary>Draws the images again in another size.</summary>
        /// <param name="size">Width and height of the icons in pixels.</param>
        public void SetSize(int size)
        {
            if (size == Size)
            {
                return;
            }

            Size = size;

            foreach (var color in Items)
            {
                Images[color] = DrawDisc(color, size);
            }
        }

        private static Image DrawDisc(Color color, int size)
        {
            var center = new SKPoint(size / 2f, size / 2f);
            var opaque = new SKColor(color.R, color.G, color.B);
            using var shader = SKShader.CreateRadialGradient(center, size / 2f, [opaque, opaque, opaque.WithAlpha(0)], [0, 0.5f, 1], SKShaderTileMode.Clamp);
            using var paint = new SKPaint { Shader = shader };
            return new Image(new Size(size, size), canvas => canvas.DrawPaint(paint));
        }

        protected override Image? GetItemImage(Color item) => Images[item];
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
    private readonly DiscRows Discs;

    private float IconSize = 64;

    public GalleryGrids(Tab tab) : base(tab, "Grids")
    {
        Rows = new NameRows(tab.Jobs, Names);
        ManyRows = new NameRows(tab.Jobs, [.. Enumerable.Range(1, 1000).Select(static number => $"Item {number}")]);
        DisabledRows = new NameRows(tab.Jobs, Names);
        NarrowRows = new NameRows(tab.Jobs, Names);
        NoRows = new NameRows(tab.Jobs, []);
        Discs = new DiscRows(tab.Jobs, [Color.White, Color.Gray, Color.Black, Color.Red, Color.Yellow, Color.Cyan], selected: [Color.White, Color.Black, Color.Yellow]);
    }

    protected override void Build(Ui ui)
    {
        ui.NextMaxWidth(SliderWidth);
        ui.Slider("Icon size", ref IconSize, 32, 128, step: 32, hasTicks: true);

        Discs.SetSize(ui.ToPixels((int)IconSize));

        BuildGrid(ui, "Few items", Rows);
        BuildGrid(ui, "Many items", ManyRows);

        using (ui.Disable(true))
        {
            BuildGrid(ui, "Disabled items", DisabledRows);
        }

        BuildGrid(ui, "Images with soft edges", Discs);
        BuildGrid(ui, "Grid for one item in a line", NarrowRows, GalleryState.Width);
        BuildGrid(ui, "Grid without items", NoRows);
    }

    private void BuildGrid<T>(Ui ui, string title, TableRows<T> rows, int width = int.MaxValue) where T : notnull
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
