namespace ValveResourceFormat.UI.Controls;

/// <summary>Context menu of a tab in a <c>ui.TabBar</c>. The items stay the same while other tabs open and close behind the menu.</summary>
/// <param name="Tab">Tab that the menu was opened for. The menu closes together with the tab.</param>
/// <param name="Position">Position of the tab when the menu was opened, from 1 on.</param>
/// <param name="Total">Number of tabs when the menu was opened.</param>
public readonly record struct TabBarMenu<T>(T Tab, int Position, int Total) where T : class, ITabItem;
