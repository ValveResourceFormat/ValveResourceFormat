using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Tab in a <c>ui.TabBar</c>, owned by the app.</summary>
public interface ITabItem
{
    string Title { get; }

    /// <summary>Full path of the file or name of the content, for the tooltip.</summary>
    string Path { get; }

    Icon Icon { get; }

    /// <summary>Whether the tab stays in front of all others and can't be closed.</summary>
    bool IsPinned { get; }

    /// <summary>Whether the content is loading, which shows in place of the icon after a moment.</summary>
    bool IsLoading { get; }
}
