namespace ValveResourceFormat.UI.Controls;

/// <summary>Row that the picture of a list shows.</summary>
/// <param name="Row">Index of the row, or -1 for a removed one.</param>
/// <param name="Top">Top edge in pixels below the top of the list, negative for a row that is cut there.</param>
/// <param name="Bottom">Bottom edge of the visible part, in pixels below the top of the list.</param>
/// <param name="ClosedRow">Index in <see cref="TreeRows{T}.ClosedRows"/> of a removed row that a transition still shows, or -1.</param>
internal readonly record struct ShownRow(int Row, int Top, int Bottom, int ClosedRow = -1);
