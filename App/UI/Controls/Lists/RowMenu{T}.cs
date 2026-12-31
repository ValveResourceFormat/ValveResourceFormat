namespace ValveResourceFormat.UI.Controls;

/// <summary>Context menu of a row.</summary>
/// <param name="Item">Item of the row that the menu was opened for, which can be gone by now.</param>
public readonly record struct RowMenu<T>(T Item);
