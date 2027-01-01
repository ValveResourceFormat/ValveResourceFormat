namespace ValveResourceFormat.UI.Controls;

/// <summary>Context menu of a row, or of empty space in a table.</summary>
/// <param name="Item">Item of the row that the menu was opened for, which can be gone by now. For empty space, the result of <see cref="TableRows{T}.GetEmptySpaceItem"/>.</param>
/// <param name="Items">Items for the commands, which were selected when the menu was opened, in the order of the rows. None for empty space.</param>
public readonly record struct RowMenu<T>(T Item, T[] Items)
{
    /// <summary>Whether the menu was opened on empty space.</summary>
    public bool IsOnEmptySpace => Items.Length == 0;
}
