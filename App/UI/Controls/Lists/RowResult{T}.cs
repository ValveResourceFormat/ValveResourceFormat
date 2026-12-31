using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Result of a list in the build with the input.</summary>
/// <param name="Action">Action of the user, or <see cref="RowAction.None"/> without an input.</param>
/// <param name="Item">Item of the focused row, which the action belongs to. The default value without a focused row.</param>
/// <param name="Button">Mouse button that selected or opened the row, or null for a key and for the mouse on empty space.</param>
/// <param name="Menu">Open context menu, which the caller builds with <c>ui.ContextMenu</c>, or null.</param>
public readonly record struct RowResult<T>(RowAction Action, T? Item, MouseButton? Button, RowMenu<T>? Menu);
