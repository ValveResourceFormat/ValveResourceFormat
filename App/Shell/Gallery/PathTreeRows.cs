#if DEBUG
using System.Runtime.CompilerServices;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Shell;

/// <summary>Paths as the top rows of a tree in <see cref="GalleryTrees"/> and <see cref="GalleryMenus"/>.</summary>
internal sealed class PathTreeRows : TreeRows<string>
{
    private readonly bool HasMenus;

    /// <param name="paths">Text of each row.</param>
    /// <param name="hasMenus">Whether each row has a context menu.</param>
    public PathTreeRows(ReadOnlySpan<string> paths, bool hasMenus = false)
    {
        HasMenus = hasMenus;
        SetTopItems(paths);
    }

    public override string? EmptyText => "No results";

    protected override bool HasChildren(string item) => false;

    protected override ReadOnlySpan<string> GetChildren(string item) => [];

    protected override void AppendItemText(string item, ref DefaultInterpolatedStringHandler text) => text.AppendLiteral(item);

    protected override Icon GetItemIcon(string item) => AppIcons.Icons["File"];

    protected override bool IsPath(string item) => true;

    protected override bool HasMenu(string item) => HasMenus;
}
#endif
