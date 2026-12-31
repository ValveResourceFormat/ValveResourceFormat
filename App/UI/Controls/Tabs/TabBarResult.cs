namespace ValveResourceFormat.UI.Controls;

/// <summary>Choice of the user in a <c>ui.TabBar</c>.</summary>
/// <param name="Selected">Tab that the user selected, or null. Can be the one that is selected already.</param>
/// <param name="Closed">Tab that the user closed, or null.</param>
/// <param name="Moved">Tab that the user dragged to another place, or null.</param>
/// <param name="MovedTo">Index of <paramref name="Moved"/> after the move.</param>
/// <param name="IsByKey">Whether a key of the bar selected the tab, so that the focus stays on the bar.</param>
/// <param name="Menu">Open context menu, which the caller builds with <c>ui.ContextMenu</c>, or null.</param>
/// <param name="IsPlusClicked">Whether the user pressed the plus button behind the last tab.</param>
public readonly record struct TabBarResult<T>(T? Selected, T? Closed, T? Moved, int MovedTo, bool IsByKey, TabBarMenu<T>? Menu, bool IsPlusClicked) where T : class, ITabItem;
