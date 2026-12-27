namespace ValveResourceFormat.UI.Core;

/// <summary>Context menu of a tab in a <c>ui.TabBar</c>. The items stay the same while tabs open and close behind the menu.</summary>
/// <param name="Tab">Tab that the menu was opened for, which can be closed by now.</param>
/// <param name="Position">Position of the tab when the menu was opened, from 1 on.</param>
/// <param name="Total">Number of tabs when the menu was opened.</param>
public readonly record struct TabBarMenu<T>(T Tab, int Position, int Total) where T : class, ITabItem;
