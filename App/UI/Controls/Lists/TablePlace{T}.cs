namespace ValveResourceFormat.UI.Controls;

/// <summary>Place in the content of a table, to show the same content there again.</summary>
/// <param name="Focused">Item of the row where keys start, or the default value for the first row.</param>
/// <param name="TopRow">Index of the first visible row, plus the hidden part of the row. Counts only in the same order.</param>
/// <param name="SortedBy">Column that sorted the rows, or null for none.</param>
/// <param name="IsDescending">Whether the column sorted downwards.</param>
public readonly record struct TablePlace<T>(T? Focused, double TopRow, TableColumn<T>? SortedBy, bool IsDescending);
