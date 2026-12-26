namespace ValveResourceFormat.UI.Core;

/// <summary>Popup that lies above the content of a <see cref="UiWindow"/>, and has the focus while open.</summary>
/// <param name="focus">Focus of the window.</param>
internal sealed class Layers(Focus focus)
{
    /// <summary>
    /// Menu bar where the title under the pointer opens its menu, or null.
    /// Reset by <see cref="Close"/>, and when the pointer leaves the bar while no menu is open.
    /// </summary>
    private Node? ActiveBar;

    /// <summary>Control that opened the popup, or null without a popup.</summary>
    public Control? Opener { get; private set; }

    /// <summary>Opens the popup of a control, starting with the next build.</summary>
    public void Open(Control opener)
    {
        Close();
        Opener = opener;
        ActiveBar = opener.Parent;
    }

    /// <summary>Closes the popup, and returns the focus at once.</summary>
    public void Close()
    {
        ActiveBar = null;
        ClosePopup();
    }

    private void ClosePopup()
    {
        if (Opener != null)
        {
            focus.Return(Opener);
            Opener = null;
        }
    }

    /// <summary>Switches to the title under the pointer, which may have no menu.</summary>
    /// <param name="hovered">Control under the pointer, or null.</param>
    public void FollowPointer(Control? hovered)
    {
        if (ActiveBar != null && hovered?.Parent == ActiveBar)
        {
            if (hovered != Opener)
            {
                ClosePopup();
                Opener = hovered.OpensPopup ? hovered : null;
            }
        }
        else if (Opener == null)
        {
            ActiveBar = null;
        }
    }

    /// <summary>Whether a press on one item of a menu can be dragged to another control.</summary>
    public bool TakesDrag(Control? control) => ActiveBar != null && control?.Role == Role.MenuItem;

    /// <summary>Whether the open popup keeps the user from a control. The menu bar stays in reach.</summary>
    public bool Covers(Control control) => Opener != null && control.Role is not (Role.MenuBar or Role.Menu or Role.MenuItem);
}
