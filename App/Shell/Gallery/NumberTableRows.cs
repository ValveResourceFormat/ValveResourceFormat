#if DEBUG
using System.Linq;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Shell;

/// <summary>Numbers from 1 on as the rows of a table in <see cref="GalleryTables"/>.</summary>
internal sealed class NumberTableRows : TableRows<int>
{
    /// <summary>Item for the menu on empty space, which is no row.</summary>
    private const int EmptySpace = -1;

    private static readonly TableColumn<int>[] Columns =
    [
        new("Text", static (item, ref text) =>
        {
            var start = item % 2 == 0 ? "Text with a line\nbreak " : "Row ";
            text.AppendLiteral(start);
            text.AppendFormatted(item);
        }),
        new("Number", static (item, ref text) => text.AppendFormatted(item))
        {
            UsualText = "1000",
            HideOrder = 1,
            Comparison = static (first, second) => first.CompareTo(second),
            StartsDescending = true,
        },
        new("Last digit", static (item, ref text) => text.AppendFormatted(item % 10))
        {
            UsualText = "0",
        },
    ];

    private readonly bool HasMenuOnEmptySpace;

    /// <param name="jobs">Owner of the background work of the tab, which sorts the rows.</param>
    /// <param name="count">Number of rows.</param>
    /// <param name="selectsSeveral">Whether several rows can be selected.</param>
    /// <param name="hasMenu">Whether empty space has a context menu.</param>
    public NumberTableRows(JobOwner jobs, int count, bool selectsSeveral = true, bool hasMenu = false) : base(jobs, Columns, selectsSeveral: selectsSeveral)
    {
        HasMenuOnEmptySpace = hasMenu;
        Set([.. Enumerable.Range(1, count)]);
    }

    protected override int GetEmptySpaceItem() => HasMenuOnEmptySpace ? EmptySpace : default;

    protected override Icon GetItemIcon(int item) => AppIcons.Icons["File"];
}
#endif
