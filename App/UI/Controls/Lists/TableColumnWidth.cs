namespace ValveResourceFormat.UI.Controls;

/// <summary>Width of a column after the user has changed the widths of a table.</summary>
/// <param name="Width">Width in pixels at 100% scale. The smallest one of a column that grows.</param>
/// <param name="Grows">Whether the column takes the free width.</param>
internal readonly record struct TableColumnWidth(float Width, bool Grows);
