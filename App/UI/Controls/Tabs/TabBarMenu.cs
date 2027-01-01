namespace ValveResourceFormat.UI.Controls;

/// <summary>Context menu of a tab in a <c>ui.TabBar</c>. The items stay the same while other tabs open and close behind the menu.</summary>
/// <param name="Tab">Tab that the menu was opened for. The menu closes together with the tab.</param>
/// <param name="HasLeft">Whether tabs that are not pinned were at the left when the menu was opened.</param>
/// <param name="HasRight">Whether tabs were at the right when the menu was opened.</param>
public readonly record struct TabBarMenu<T>(T Tab, bool HasLeft, bool HasRight) where T : class, ITabItem;
