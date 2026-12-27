namespace ValveResourceFormat.UI.Core;

/// <summary>Menu and tooltip above the content of a <see cref="UiWindow"/>, and the item that the pointer or a key has chosen.</summary>
/// <param name="focus">Focus of the window.</param>
internal sealed class Layers(Focus focus)
{
    /// <summary>Menu bar where the title under the pointer opens its menu, or null.</summary>
    private Node? ActiveBar;

    /// <summary>Item under the pointer after the last move, or null. A key can choose another item while the pointer rests.</summary>
    private Control? Pointed;

    /// <summary>Open menu, or null.</summary>
    public ShownMenu? Menu { get; private set; }

    /// <summary>Number of menus opened so far. Tells a new menu from the last one of the same control.</summary>
    public int MenuCount { get; private set; }

    public Tooltip Tooltip { get; } = new();

    /// <summary>Control that opened the menu, or null without a menu.</summary>
    public Control? Opener => Menu?.Opener;

    public bool IsBarFocused => focus.Control is { Role: Role.MenuBar };

    /// <summary>Menu bar that has the focus or the title of the open menu, or null.</summary>
    public Control? Bar
    {
        get
        {
            var bar = Opener == null ? focus.Control : Opener.Parent as Control;
            return bar is { Role: Role.MenuBar } ? bar : null;
        }
    }

    /// <summary>Whether a menu is open or the menu bar has the focus, so that keys choose items.</summary>
    public bool IsActive => Menu != null || IsBarFocused;

    /// <summary>Highlighted item of the open menu or of the focused menu bar, or null.</summary>
    public Control? Chosen
    {
        get;
        set
        {
            field?.IsChosenItem = false;
            field = value;
            field?.IsChosenItem = true;
        }
    }

    /// <summary>Whether to choose the first item of <see cref="Menu"/> once the items are built.</summary>
    public bool ChoosesFirst { get; set; }

    /// <summary>Opens a menu in place of the current one, starting with the next build.</summary>
    public void Open(ShownMenu menu)
    {
        Menu = menu;
        MenuCount++;
        ActiveBar = menu.Opener.OpensPopup ? menu.Opener.Parent : null;
        Pointed = null;
        Chosen = null;
        ChoosesFirst = menu.IsByKey;
    }

    /// <summary>Closes the menu or leaves the menu bar, and returns the focus at once.</summary>
    public void Close()
    {
        Menu = null;
        ActiveBar = null;
        Pointed = null;
        Chosen = null;
        focus.Return();
    }

    /// <summary>Closes the menu, and gives the focus to the menu bar. Call <see cref="Focus.Lose"/> first.</summary>
    /// <param name="bar">Menu bar.</param>
    /// <param name="item">Item of the bar to choose.</param>
    public void FocusBar(Control bar, Control item)
    {
        Menu = null;
        ActiveBar = null;
        Chosen = item;
        focus.Set(bar);
    }

    /// <summary>Stops opening menus under the pointer.</summary>
    public void StopFollowing() => ActiveBar = null;

    /// <summary>Chooses the item under the pointer after a move. Along the bar of an open menu, switches to the title there, which may have no menu.</summary>
    /// <param name="hovered">Control under the pointer, or null.</param>
    public void FollowPointer(Control? hovered)
    {
        if (ActiveBar != null && hovered?.Parent == ActiveBar)
        {
            if (hovered != Opener)
            {
                SwitchTo(hovered);
            }
        }
        else if (Menu == null)
        {
            ActiveBar = null;
        }

        var item = hovered is { Role: Role.MenuItem } && hovered != Opener ? hovered : null;

        if (item != null && IsActive)
        {
            Chosen = item;
        }
        else if (Menu != null && Chosen == Pointed)
        {
            // An item that a key has chosen stays, and the focused bar always keeps one
            Chosen = null;
        }

        Pointed = item;
    }

    private void SwitchTo(Control title)
    {
        if (title.OpensPopup)
        {
            Open(new ShownMenu(title, IsByKey: false));
            return;
        }

        Menu = null;
        Chosen = null;
        focus.Return();
    }

    /// <summary>Whether a press on the title of a menu can be dragged to another control.</summary>
    public bool TakesDrag(Control? pressed, Control? control)
        => ActiveBar != null && pressed is { OpensPopup: true } && control is { Role: Role.MenuItem };

    /// <summary>Whether the open menu keeps the user from a control. The menu bar of the menu stays in reach.</summary>
    public bool Covers(Control control)
        => Menu != null && !control.IsInPopup && control != ActiveBar && control.Parent != ActiveBar;

    /// <summary>Whether to underline the access key of an item, which begins with the first use of the keyboard.</summary>
    public bool ShowsAccessKey(Control item) => IsActive && focus.IsKeyboardUsed && !Covers(item);
}
