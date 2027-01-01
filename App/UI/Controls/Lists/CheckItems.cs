using System.Collections.Immutable;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Items with check boxes for <see cref="CheckTreeControl"/> or <see cref="CheckListControl"/>. Never changes, so any thread can use it.</summary>
public sealed class CheckItems
{
    private const char PathSeparator = '/';

    /// <summary>First item with each path.</summary>
    private readonly Dictionary<string, CheckItem> ItemsByPath;

    /// <summary>Items without a group around, in the order of the rows.</summary>
    internal List<CheckItem> TopItems { get; } = [];

    /// <summary>Creates the items of a list.</summary>
    /// <param name="texts">Text of each row, which identifies the item.</param>
    public CheckItems(IEnumerable<string> texts)
    {
        ItemsByPath = [];

        foreach (var text in texts)
        {
            var item = new CheckItem(text, text);
            ItemsByPath.TryAdd(text, item);
            TopItems.Add(item);
        }
    }

    /// <summary>
    /// Creates the items of a tree, in the order of the first path with each name. Paths that differ only in case are one item.
    /// A group without a path of its own is checked when all items directly below are.
    /// </summary>
    /// <param name="paths">Path of each item, such as "Clip/Player Clip".</param>
    /// <param name="isChecked">Callback that returns whether the item with a path is checked at the start.</param>
    /// <param name="checkedPaths">Paths of the items that are checked at the start, whatever the case.</param>
    public CheckItems(IEnumerable<string> paths, Func<string, bool> isChecked, out ImmutableHashSet<string> checkedPaths)
    {
        ItemsByPath = new Dictionary<string, CheckItem>(StringComparer.OrdinalIgnoreCase);
        var states = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

        foreach (var path in paths)
        {
            AddPath(path);
            states[path] = isChecked(path);
        }

        var checkedAtStart = ImmutableHashSet.CreateBuilder<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in TopItems)
        {
            AddChecked(item, states, checkedAtStart);
        }

        checkedPaths = checkedAtStart.ToImmutable();
    }

    /// <summary>Adds the missing items of a path. A separator at the start belongs to the first name.</summary>
    private void AddPath(string path)
    {
        var siblings = TopItems;
        var end = 0;

        while (end < path.Length)
        {
            var start = end;
            end = path.IndexOf(PathSeparator, end + 1, StringComparison.Ordinal);

            if (end < 0)
            {
                end = path.Length;
            }

            var itemPath = path[..end];

            if (!ItemsByPath.TryGetValue(itemPath, out var item))
            {
                item = new CheckItem(itemPath, path[start..end].TrimStart(PathSeparator));
                ItemsByPath.Add(itemPath, item);
                siblings.Add(item);
            }

            siblings = item.Children;
        }
    }

    /// <summary>Adds the paths of an item and all items below that are checked at the start.</summary>
    /// <param name="item">Item to add.</param>
    /// <param name="states">Whether each item with a path of its own is checked.</param>
    /// <param name="checkedPaths">Set that gets the paths.</param>
    /// <returns>Whether the item is checked.</returns>
    private static bool AddChecked(CheckItem item, Dictionary<string, bool> states, ImmutableHashSet<string>.Builder checkedPaths)
    {
        var areChildrenChecked = true;

        foreach (var child in item.Children)
        {
            areChildrenChecked &= AddChecked(child, states, checkedPaths);
        }

        if (!states.TryGetValue(item.Path, out var isChecked))
        {
            isChecked = areChildrenChecked;
        }

        if (isChecked)
        {
            checkedPaths.Add(item.Path);
        }

        return isChecked;
    }

    /// <summary>Checks or unchecks an item and everything below. The items above don't change.</summary>
    /// <param name="checkedPaths">Paths of the checked items before the change.</param>
    /// <param name="path">Path of the item.</param>
    /// <param name="isChecked">New state of the item.</param>
    /// <returns>Paths of the checked items after the change. The same set when nothing changes or no item has the path.</returns>
    public ImmutableHashSet<string> Check(ImmutableHashSet<string> checkedPaths, string path, bool isChecked)
        => Find(path) is { } item ? Check(checkedPaths, item, isChecked) : checkedPaths;

    private static ImmutableHashSet<string> Check(ImmutableHashSet<string> checkedPaths, CheckItem item, bool isChecked)
    {
        checkedPaths = isChecked ? checkedPaths.Add(item.Path) : checkedPaths.Remove(item.Path);

        foreach (var child in item.Children)
        {
            checkedPaths = Check(checkedPaths, child, isChecked);
        }

        return checkedPaths;
    }

    /// <summary>Finds the item with a path, or returns null.</summary>
    internal CheckItem? Find(string path) => ItemsByPath.GetValueOrDefault(path);

    /// <summary>Lists all items in the order of the rows, each before the ones below.</summary>
    internal List<CheckItem> ListAll()
    {
        var items = new List<CheckItem>(ItemsByPath.Count);
        AddAll(TopItems);
        return items;

        void AddAll(List<CheckItem> siblings)
        {
            foreach (var item in siblings)
            {
                items.Add(item);
                AddAll(item.Children);
            }
        }
    }
}
