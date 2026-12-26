namespace ValveResourceFormat.UI.Core;

/// <summary>Choice of the user in a <c>ui.TabBar</c>.</summary>
/// <param name="Selected">Tab that the user selected, or null. Can be the one that is selected already.</param>
/// <param name="Closed">Tab that the user closed, or null.</param>
/// <param name="IsByKey">Whether a key of the bar selected the tab, so that the focus stays on the bar.</param>
public readonly record struct TabBarResult<T>(T? Selected, T? Closed, bool IsByKey) where T : class, ITabItem;
