using System.Drawing;

namespace ValveResourceFormat.UI.Core;

/// <summary>Context menu over the picture of a <c>ui.Viewport</c>. The view builds <c>ui.ContextMenu()</c> while <see cref="IsOpen"/> is true. UI thread only.</summary>
public sealed class ViewportMenu
{
    /// <summary>Control of the last build, or null before the first one.</summary>
    private Control? Viewport;

    /// <summary>Whether the menu is open. Set in each build of the viewport, also in the one that returns the chosen item.</summary>
    public bool IsOpen { get; private set; }

    /// <summary>Opens the menu in the next build, in place of any other menu. Call only after the first build of the viewport.</summary>
    /// <param name="position">Pixel of the picture that the menu opens at.</param>
    /// <param name="isByKey">Whether a key opens the menu, which starts with the first item chosen.</param>
    public void Open(Point position, bool isByKey)
    {
        position.Offset(Viewport!.Place.Location);
        Viewport.Page!.OpenMenu(Viewport, new Rectangle(position, Size.Empty), isByKey);
    }

    internal void Update(Ui ui, Control viewport)
    {
        Viewport = viewport;
        IsOpen = ui.GetMenu(viewport) != null;
    }
}
