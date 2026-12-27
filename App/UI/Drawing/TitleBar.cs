using System.Drawing;
using System.Runtime.InteropServices;

namespace ValveResourceFormat.UI.Drawing;

/// <summary>Title bar in the last layout of a window, for the platform. Not safe for several threads.</summary>
public sealed class TitleBar
{
    /// <summary>Controls and open menu in build order, in pixels of the window. The last one at a point counts.</summary>
    private readonly List<(Rectangle Place, TitleBarPart Part)> Controls = [];

    /// <summary>Height in pixels from the top of the window, tab bar included, or 0 without a title bar.</summary>
    public int Height { get; set; }

    /// <summary>Smallest width of the content at 100% scale that shows the whole title bar.</summary>
    public float SmallestWidth { get; set; }

    /// <summary>Whether a menu is open, anywhere in the window.</summary>
    public bool IsMenuOpen { get; set; }

    /// <summary>Whether a menu is open or the menu bar has the focus.</summary>
    public bool IsMenuActive { get; set; }

    public void ClearControls() => Controls.Clear();

    /// <summary>Adds a control above all others, unless the control is below the title bar or clipped out of view.</summary>
    /// <param name="place">Visible part of the control in pixels of the window.</param>
    /// <param name="part">Part that <see cref="Find"/> returns there.</param>
    public void Add(Rectangle place, TitleBarPart part)
    {
        var isVisible = place.Width > 0 && place.Height > 0;

        if (isVisible && place.Top < Height)
        {
            Controls.Add((place, part));
        }
    }

    /// <summary>Finds the part at a point in pixels of the window.</summary>
    public TitleBarPart Find(Point point)
    {
        if (point.Y >= Height)
        {
            return TitleBarPart.None;
        }

        for (var i = Controls.Count - 1; i >= 0; i--)
        {
            if (Controls[i].Place.Contains(point))
            {
                return Controls[i].Part;
            }
        }

        return TitleBarPart.Free;
    }

    /// <summary>Copies all values without allocating, once the list is large enough.</summary>
    /// <returns>Whether any value has changed.</returns>
    public bool CopyFrom(TitleBar other)
    {
        var controls = CollectionsMarshal.AsSpan(other.Controls);
        var hasSameSize = Height == other.Height && SmallestWidth == other.SmallestWidth;
        var hasSameMenu = IsMenuOpen == other.IsMenuOpen && IsMenuActive == other.IsMenuActive;

        if (hasSameSize && hasSameMenu && controls.SequenceEqual(CollectionsMarshal.AsSpan(Controls)))
        {
            return false;
        }

        Height = other.Height;
        SmallestWidth = other.SmallestWidth;
        IsMenuOpen = other.IsMenuOpen;
        IsMenuActive = other.IsMenuActive;
        Controls.Clear();
        Controls.AddRange(controls);
        return true;
    }
}
