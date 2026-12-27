using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Core;

/// <summary>Tab in a <c>ui.TabBar</c>, owned by the app.</summary>
public interface ITabItem
{
    string Title { get; }

    /// <summary>Full path of the file or name of the content, for the tooltip.</summary>
    string Path { get; }

    Icon Icon { get; }
}
