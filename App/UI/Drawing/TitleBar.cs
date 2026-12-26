using System.Drawing;

namespace ValveResourceFormat.UI.Drawing;

/// <summary>Places in the title bar, in pixels of the window. All free space in the bar moves the window.</summary>
public readonly record struct TitleBar
{
    /// <summary>Height from the top of the window, or 0 without a title bar.</summary>
    public int Height { get; init; }

    /// <summary>Logo, which takes the mouse like the content of the window.</summary>
    public Rectangle Logo { get; init; }

    /// <summary>Items of the menu bar, which take the mouse like the content of the window.</summary>
    public Rectangle MenuBar { get; init; }

    /// <summary>Open menu, which begins inside the title bar and takes the mouse, or empty without one.</summary>
    public Rectangle OpenMenu { get; init; }

    /// <summary>Button of the app, beside the three buttons of the system.</summary>
    public Rectangle AppButton { get; init; }

    public Rectangle Minimize { get; init; }

    /// <summary>Maximize or restore button.</summary>
    public Rectangle Maximize { get; init; }

    public Rectangle Close { get; init; }

    /// <summary>Whether the system handles the mouse at a point, which excludes the logo, the menu bar and the open menu.</summary>
    public bool IsHandledBySystem(Point point)
    {
        var isOnContent = Logo.Contains(point) || MenuBar.Contains(point) || OpenMenu.Contains(point);
        return point.Y < Height && !isOnContent;
    }
}
