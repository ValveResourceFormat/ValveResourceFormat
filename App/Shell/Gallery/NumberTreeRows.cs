#if DEBUG
using System.Linq;
using System.Runtime.CompilerServices;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Shell;

/// <summary>Numbers as a tree in the <see cref="GalleryTrees"/>. Each one contains those that have one digit more.</summary>
internal sealed class NumberTreeRows : TreeRows<int>
{
    private const int FirstLeaf = 10_000;

    public NumberTreeRows()
    {
        SetRoot(1);
    }

    protected override bool HasChildren(int item) => item < FirstLeaf;

    protected override ReadOnlySpan<int> GetChildren(int item) => Enumerable.Range(item * 10, 10).ToArray();

    protected override void AppendItemText(int item, ref DefaultInterpolatedStringHandler text)
    {
        var kind = HasChildren(item) ? "Row " : "File with a long name ";
        text.AppendLiteral(kind);
        text.AppendFormatted(item);
    }

    protected override Icon GetItemIcon(int item)
    {
        var name = HasChildren(item) ? "Folder" : "File";
        return AppIcons.Icons[name];
    }
}
#endif
