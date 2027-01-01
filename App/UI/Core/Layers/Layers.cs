using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Core;

/// <summary>Dialogs, menu and tooltip above the content of a <see cref="UiWindow"/>, and the chosen item of the menu.</summary>
/// <param name="focus">Focus of the window.</param>
internal sealed class Layers(Focus focus)
{
    /// <summary>Size of a menu that begins to open, as a part of the final size.</summary>
    private const float SmallestMenuScale = 0.7f;

    /// <summary>Menu bar where the title under the pointer opens its menu, or null.</summary>
    private Node? ActiveBar;

    /// <summary>Transition of <see cref="Menu"/> to the final size, or null until the first painted build.</summary>
    private Transition? Growth;

    /// <summary>Whether the pointer has chosen <see cref="Chosen"/>, and not a key.</summary>
    private bool IsChosenByPointer;

    /// <summary>Dialogs that wait until the open ones close, in the order of the questions.</summary>
    private readonly List<Dialog> WaitingDialogs = [];

    /// <summary>Whether <see cref="Block"/> keeps the user from the content.</summary>
    private bool IsContentBlocked;

    /// <inheritdoc cref="UiWindow.UrgentJobs"/>
    public JobOwner? UrgentJobs { get; set; }

    /// <summary>Open dialogs, each over the one before.</summary>
    public List<Dialog> Dialogs { get; } = [];

    /// <summary>Dialog that takes the input, or null.</summary>
    public Dialog? TopDialog => Dialogs.Count > 0 ? Dialogs[^1] : null;

    /// <summary>Popover that takes the input, or null.</summary>
    public Popover? Popover => TopDialog as Popover;

    /// <summary>Open menu, or null.</summary>
    public ShownMenu? Menu { get; private set; }

    /// <summary>Number of menus opened so far. Tells a new menu from the last one of the same control.</summary>
    public int MenuCount { get; private set; }

    public Tooltip Tooltip { get; } = new();

    /// <summary>Control that opened the menu, or null without a menu.</summary>
    public Control? Opener => Menu?.Opener;

    /// <summary>Box of the dropdown whose list is open, which gets the keys, texts and moves of the pointer. Null without one.</summary>
    public Control? Dropdown => Opener is { Role: Role.Dropdown } ? Opener : null;

    public bool IsBarFocused => focus.Control is { Role: Role.MenuBar };

    /// <summary>Menu bar that has the focus or the title of the open menu, or null.</summary>
    public Control? Bar
    {
        get
        {
            var bar = Opener == null ? focus.Control : Opener.Container as Control;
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
            IsChosenByPointer = false;
        }
    }

    /// <summary>Whether to choose the first item of <see cref="Menu"/> once the items are built.</summary>
    public bool ChoosesFirst { get; set; }

    /// <summary>Opens a dialog with the next build, or once the open ones are closed.</summary>
    public void Add(Dialog dialog) => WaitingDialogs.Add(dialog);

    /// <summary>Removes the closed dialogs, and opens the next one and all urgent ones. Call at the start of each build.</summary>
    public void UpdateDialogs()
    {
        // A cancelled job closes its dialog only a little later
        WaitingDialogs.RemoveAll(static dialog => dialog.IsClosed || dialog.Job!.IsCancelled);

        if (WaitingDialogs.Count > 0)
        {
            // A dialog opens only once no other one is open
            Popover?.Cancel();
        }

        Dialogs.RemoveAll(static dialog => dialog.IsClosed);

        foreach (var dialog in WaitingDialogs.ToArray())
        {
            var owner = dialog.Job!.Owner;

            if (TopDialog == null || owner == TopDialog.Jobs || owner == UrgentJobs)
            {
                WaitingDialogs.Remove(dialog);

                if (dialog.CanOpen)
                {
                    Open(dialog);
                }
                else
                {
                    dialog.Cancel();
                }
            }
        }
    }

    /// <summary>Opens a dialog or popover at once, above the open ones.</summary>
    public void Open(Dialog dialog)
    {
        focus.RequestReturn();
        dialog.Page.FocusLast();
        Dialogs.Add(dialog);
        Tooltip.Hide();
    }

    /// <summary>Closes the popover whose opener the user can no longer press. Call once the content is built, and after the layout.</summary>
    /// <returns>Whether a popover has closed.</returns>
    public bool CloseLostPopover(Ui ui)
    {
        if (Popover is not { } popover || popover.HasOpener(ui))
        {
            return false;
        }

        popover.Cancel();
        return Dialogs.Remove(popover);
    }

    /// <summary>Keeps the user from the content and from all open dialogs, until <see cref="Unblock"/>.</summary>
    public void Block()
    {
        focus.RequestReturn();
        IsContentBlocked = true;

        foreach (var dialog in Dialogs)
        {
            dialog.IsBlocked = true;
        }
    }

    /// <summary>Ends <see cref="Block"/>, and returns the focus with the next build.</summary>
    public void Unblock()
    {
        IsContentBlocked = false;

        foreach (var dialog in Dialogs)
        {
            dialog.IsBlocked = false;
        }
    }

    /// <summary>Whether <see cref="Block"/> or a dialog above keeps the user from a dialog, or from the content of the window.</summary>
    /// <param name="dialog">Dialog, or null for the content of the window.</param>
    public bool IsOutOfReach(Dialog? dialog)
    {
        var isBlocked = dialog == null ? IsContentBlocked : dialog.IsBlocked;
        return isBlocked || dialog != TopDialog;
    }

    /// <summary>Whether a dialog, <see cref="Block"/> or <see cref="Ui.Block"/> keeps the user from a control. The buttons of the system stay in reach.</summary>
    public bool IsOutOfReach(Control control)
        => control.IsBlocked || (control.TitleBarPart == TitleBarPart.Control && IsOutOfReach(control.Dialog));

    /// <summary>Opens a menu in place of the current one, starting with the next build. Only a menu without one before grows.</summary>
    public void Open(ShownMenu menu)
    {
        Growth = Menu == null ? null : default(Transition);
        Menu = menu;
        MenuCount++;
        ActiveBar = menu.Opener.Container is Control { Role: Role.MenuBar } bar ? bar : null;
        Chosen = null;
        ChoosesFirst = menu.IsByKey;
    }

    /// <summary>Opens the popup of a control, or closes the popup when it is open.</summary>
    /// <param name="opener">Control that opens the popup.</param>
    /// <param name="isByKey">Whether the popup starts with the first item chosen.</param>
    public void Toggle(Control opener, bool isByKey)
    {
        if (Opener == opener)
        {
            Close();
        }
        else
        {
            Open(new ShownMenu(opener, isByKey));
        }
    }

    /// <summary>Gets the size of the picture of the menu, 1 for the final size. Call in each painted build with a menu.</summary>
    public float UpdateMenuScale(Ui ui)
    {
        Growth ??= Transition.Start(ui);
        return float.Lerp(1, SmallestMenuScale, Growth.Value.Update(ui));
    }

    /// <summary>Closes the menu or leaves the menu bar, and returns the focus at once.</summary>
    public void Close()
    {
        var opener = Opener;
        Menu = null;
        ActiveBar = null;
        Chosen = null;
        focus.Return();
        opener?.Call(static (control, _) => control.OnPopupClosed(), this);
    }

    /// <summary>Closes the menu, and gives the focus to the menu bar. Call <see cref="Focus.Lose"/> first.</summary>
    /// <param name="bar">Menu bar.</param>
    /// <param name="item">Item of the bar to choose.</param>
    public void FocusBar(Control bar, Control item)
    {
        var opener = Opener;
        Menu = null;
        ActiveBar = null;
        Chosen = item;
        focus.Set(bar);
        opener?.Call(static (control, _) => control.OnPopupClosed(), this);
    }

    /// <summary>Stops opening menus under the pointer.</summary>
    public void StopFollowing() => ActiveBar = null;

    /// <summary>Chooses the item under the pointer after a move. Along the bar of an open menu, switches to the title there, which may have no menu.</summary>
    /// <param name="hovered">Control under the pointer, or null.</param>
    public void FollowPointer(Control? hovered)
    {
        if (ActiveBar != null && hovered?.Container == ActiveBar)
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
            IsChosenByPointer = true;
        }
        else if (Menu != null && IsChosenByPointer)
        {
            // An item that a key has chosen stays, and the focused bar always keeps one
            Chosen = null;
        }
    }

    private void SwitchTo(Control title)
    {
        if (title is { OpensPopup: true, IsEnabled: true })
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

    /// <summary>Whether a dialog or the open menu keeps the user from a control. The menu bar of the menu and the box of an open dropdown stay in reach.</summary>
    public bool Covers(Control control)
    {
        var isInReach = control.IsInPopup || control == Dropdown || control == ActiveBar || control.Container == ActiveBar;
        return (Menu != null && !isInReach) || IsOutOfReach(control);
    }

    /// <summary>Whether to underline the access key of an item, which begins with the first use of the keyboard.</summary>
    public bool ShowsAccessKey(Control item) => IsActive && focus.IsKeyboardUsed && !Covers(item);
}
