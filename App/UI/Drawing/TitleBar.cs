using System.Drawing;

namespace ValveResourceFormat.UI.Drawing;

/// <summary>Places in the title bar, in pixels of the window. All free space moves the window.</summary>
public readonly record struct TitleBar
{
    /// <summary>Height from the top of the window, tab bar included, or 0 without a title bar.</summary>
    public int Height { get; init; }

    /// <summary>Logo, which takes the mouse like the content of the window.</summary>
    public Rectangle Logo { get; init; }

    /// <summary>Items of the menu bar, which take the mouse like the content of the window.</summary>
    public Rectangle MenuBar { get; init; }

    /// <summary>All tabs with the buttons that scroll them, which take the mouse like the content of the window. Spans both tab bars of two panes.</summary>
    public Rectangle Tabs { get; init; }

    /// <summary>Open menu, which takes the mouse where it covers the title bar, or empty without one.</summary>
    public Rectangle OpenMenu { get; init; }

    /// <summary>Whether the menu bar has the focus, without an open menu.</summary>
    public bool IsMenuBarFocused { get; init; }

    /// <summary>Whether a menu is open or the menu bar has the focus.</summary>
    public bool IsMenuActive => IsMenuBarFocused || !OpenMenu.IsEmpty;

    /// <summary>Button of the app, beside the three buttons of the system.</summary>
    public Rectangle AppButton { get; init; }

    public Rectangle Minimize { get; init; }

    /// <summary>Maximize or restore button.</summary>
    public Rectangle Maximize { get; init; }

    public Rectangle Close { get; init; }

    /// <summary>Whether the system handles the mouse at a point, because no control of the app is there.</summary>
    public bool IsHandledBySystem(Point point)
    {
        var isOnContent = Logo.Contains(point) || MenuBar.Contains(point) || Tabs.Contains(point) || OpenMenu.Contains(point);
        return point.Y < Height && !isOnContent;
    }
}
