namespace ValveResourceFormat.UI.Controls;

/// <summary>Choice of the user in a <c>ui.InnerTabBar</c>.</summary>
/// <param name="Selected">Tab that the user selected, or null. Can be the one that is selected already.</param>
/// <param name="IsByKey">Whether a key of the bar selected the tab, so that the focus stays on the bar.</param>
public readonly record struct InnerTabBarResult<T>(T? Selected, bool IsByKey) where T : class, IInnerTabItem;
