using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Rows with check boxes, which are never selected. The view keeps them for a <see cref="CheckTreeControl"/> or <see cref="CheckListControl"/>.</summary>
public sealed class CheckRows : TreeRows<CheckItem>
{
    public CheckItems Items { get; }

    internal override bool SelectsNone => true;

    /// <param name="items">Items of a list or tree.</param>
    /// <param name="startsFolded">Whether the groups of a tree start closed. A single item at the top is always open.</param>
    /// <param name="openPaths">Paths of the groups that start open all the same. The groups around them stay closed. A path without an item does nothing.</param>
    public CheckRows(CheckItems items, bool startsFolded = false, params ReadOnlySpan<string> openPaths)
    {
        Items = items;
        var topItems = items.TopItems;

        if (!startsFolded)
        {
            OpenAll(topItems);
        }
        else if (topItems is [var root])
        {
            Open(root);
        }

        foreach (var path in openPaths)
        {
            if (items.Find(path) is { } item)
            {
                Open(item);
            }
        }

        SetTopItems(CollectionsMarshal.AsSpan(topItems));
        HasTopArrows = topItems.Count > 1 && topItems.Exists(HasChildren);

        if (Count > 0)
        {
            FocusRow(0);
        }
    }

    private void OpenAll(List<CheckItem> items)
    {
        foreach (var item in items)
        {
            Open(item);
            OpenAll(item.Children);
        }
    }

    /// <summary>Whether the user can open and close a row. A single top row has no arrow, and stays open.</summary>
    internal override bool CanFold(int row) => base.CanFold(row) && (HasTopArrows || GetDepth(row) > 0);

    protected override bool HasChildren(CheckItem item) => item.Children.Count > 0;

    protected override ReadOnlySpan<CheckItem> GetChildren(CheckItem item) => CollectionsMarshal.AsSpan(item.Children);

    protected override void AppendItemText(CheckItem item, ref DefaultInterpolatedStringHandler text) => text.AppendLiteral(item.Text);

    internal string GetPath(int row) => GetItem(row).Path;
}
