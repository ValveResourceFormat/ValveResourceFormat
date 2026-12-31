#if DEBUG
using System.Linq;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Shell;

/// <summary>Numbers from 1 on as the rows of a table in the <see cref="Gallery"/>.</summary>
internal sealed class GalleryTable : TableRows<int>
{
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

    /// <summary>Owner of the sorting, which goes on without a tab.</summary>
    private static readonly JobOwner Jobs = new();

    public GalleryTable(int count) : base(Jobs, Columns)
    {
        Set([.. Enumerable.Range(1, count)]);
    }

    protected override Icon GetItemIcon(int item) => AppIcons.Icons["File"];
}
#endif
