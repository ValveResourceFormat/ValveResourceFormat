using Source2Viewer.UI.Drawing;

namespace Source2Viewer.UI.Core;

/// <summary>Tab in a <c>ui.TabBar</c>, owned by the app.</summary>
public interface ITabItem
{
    string Title { get; }

    Icon Icon { get; }
}
