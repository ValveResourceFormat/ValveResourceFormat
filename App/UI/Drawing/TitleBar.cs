using System.Drawing;

namespace Source2Viewer.UI.Drawing;

/// <summary>Places in the title bar, in pixels of the window. All free space in the bar moves the window.</summary>
public readonly record struct TitleBar
{
    /// <summary>Height from the top of the window, or 0 without a title bar.</summary>
    public int Height { get; init; }

    /// <summary>Logo, which takes the mouse like the content of the window.</summary>
    public Rectangle Logo { get; init; }

    /// <summary>Button of the app, beside the three buttons of the system.</summary>
    public Rectangle AppButton { get; init; }

    public Rectangle Minimize { get; init; }

    /// <summary>Maximize or restore button.</summary>
    public Rectangle Maximize { get; init; }

    public Rectangle Close { get; init; }

    /// <summary>Whether the system handles the mouse at a point, as everywhere in the bar but on the logo.</summary>
    public bool IsHandledBySystem(Point point) => point.Y < Height && !Logo.Contains(point);
}
