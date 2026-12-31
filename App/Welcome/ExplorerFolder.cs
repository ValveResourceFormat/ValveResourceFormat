using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.Welcome;

/// <summary>Row of the <see cref="Explorer"/> that opens to show other rows.</summary>
/// <param name="text">Text of the row.</param>
/// <param name="icon">Icon of the row.</param>
/// <param name="items">Rows below, from top to bottom.</param>
internal class ExplorerFolder(string text, Icon icon, ExplorerItem[] items) : ExplorerItem(text, icon)
{
    /// <summary>Whether a filter has matched an item since the start of the app.</summary>
    private bool HasMatched;

    /// <summary>All rows below, from top to bottom. A change shows with the next <see cref="Filter"/>.</summary>
    public ExplorerItem[] Items { get; protected set; } = items;

    /// <summary>Items that match the filter.</summary>
    public ExplorerItem[] ShownItems { get; private set; } = items;

    /// <summary>Updates <see cref="ShownItems"/>.</summary>
    /// <param name="filter">Text that an item has to contain, or empty for all items.</param>
    /// <returns>Whether a filter has matched for the first time.</returns>
    public bool Filter(string filter)
    {
        ShownItems = Array.FindAll(Items, item => item.Contains(filter));

        var isFirstMatch = !HasMatched && filter.Length > 0 && ShownItems.Length > 0;
        HasMatched |= isFirstMatch;
        return isFirstMatch;
    }
}
