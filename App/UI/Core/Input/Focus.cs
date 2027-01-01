using System.Threading;

namespace ValveResourceFormat.UI.Core;

/// <summary>Keyboard focus of a <see cref="UiWindow"/>. Moves by a mouse press, by Tab, and by a request of a <see cref="Page"/>.</summary>
/// <param name="ui">Builder of the window, with the controls of the last build.</param>
internal sealed class Focus(Ui ui)
{
    /// <summary>Last result of <see cref="GetNextNumber"/>. Shared by all windows, because a page can move to another window.</summary>
    private static long LastNumber;

    /// <summary>Number of the last focus move while no dialog was open.</summary>
    private long LastContentMove;

    /// <summary>
    /// Number of the last focus move in the topmost dialog, or in the content without one.
    /// Every <see cref="Page.FocusRequest"/> there with a lower number is cancelled.
    /// </summary>
    private long LastMove
    {
        get => ui.Layers.TopDialog?.LastFocusMove ?? LastContentMove;
        set
        {
            if (ui.Layers.TopDialog is { } dialog)
            {
                dialog.LastFocusMove = value;
            }
            else
            {
                LastContentMove = value;
            }
        }
    }

    /// <summary>
    /// Node from which Tab continues, or null for the start of the window.
    /// Usually <see cref="Control"/>, or the closest remaining parent after that control was removed.
    /// </summary>
    public Node? Start { get; private set; }

    /// <summary>Whether <see cref="Control"/> has the focus only for the menu bar or a menu, until <see cref="Return"/>.</summary>
    private bool IsTemporary;

    /// <summary>Value of <see cref="Start"/> before the focus became temporary, or null.</summary>
    private Node? Before;

    /// <summary><see cref="Start"/> in the content. The menu bar and the opener of a menu don't count.</summary>
    public Node? ContentStart => IsTemporary ? Before : Start;

    /// <summary>Last focused node outside of menus and dialogs, or the closest remaining parent. Null for none.</summary>
    private Node? LastInContent;

    /// <summary>Control that gets the keys, or null.</summary>
    public Control? Control { get; private set; }

    /// <summary>Whether Space is held since a press on <see cref="Control"/>.</summary>
    public bool IsSpaceHeld { get; set; }

    /// <summary>Whether the last press was a key and not a mouse button, which shows the focus ring. A key that a viewport uses counts as a mouse button.</summary>
    public bool IsKeyboardUsed { get; set; }

    /// <summary>Whether a control shows the focus ring.</summary>
    public bool HasRing(Control control)
    {
        var isShown = control.ShowsRingAfterPress || (IsKeyboardUsed && !IsTemporary);
        return control == Control && isShown && ui.IsWindowActive;
    }

    /// <summary>Gets a number for a focus move or request, higher than all before.</summary>
    public static long GetNextNumber() => Interlocked.Increment(ref LastNumber);

    /// <summary>Moves the focus to a control. Cancels the pending requests of all pages, unless the control is the menu bar. Call <see cref="Lose"/> first.</summary>
    public void Set(Control control)
    {
        var isBar = control.Role == Role.MenuBar;

        if (!isBar)
        {
            LastMove = GetNextNumber();
        }

        SetControl(control, isTemporary: isBar);
    }

    private void SetControl(Control control, bool isTemporary)
    {
        if (!isTemporary)
        {
            Before = null;

            for (var page = control.Page; page != null; page = FindOuterPage(page))
            {
                if (FindOuterPage(page)?.LastFocused is { } before && !IsInside(before, page.Root))
                {
                    page.FocusedBefore = before;
                }

                page.LastFocused = control;
            }

            if (control.Dialog == null)
            {
                LastInContent = control;
            }
        }
        else if (!IsTemporary)
        {
            Before = Start;
        }

        IsTemporary = isTemporary;
        Control = control;
        Control.IsFocused = true;
        Start = control;
    }

    /// <summary>Takes the focus from <see cref="Control"/>. Tab still continues from there.</summary>
    /// <returns>Control with a result for the next build, or null.</returns>
    public Control? Lose()
    {
        if (Control is not { } control)
        {
            return null;
        }

        Control = null;
        control.IsFocused = false;
        IsSpaceHeld = false;

        return control.Send(ui, new InputEvent { Kind = InputKind.FocusLost }) ? control : null;
    }

    /// <summary>Takes the last change of <see cref="Control"/> before a command runs, and leaves the focus there.</summary>
    /// <returns>Control with a result for the next build, or null.</returns>
    public Control? TakeChange()
        => Control != null && Control.Send(ui, new InputEvent { Kind = InputKind.ChangeRequested }) ? Control : null;

    /// <summary>Finds the page around another one. Null for the page of the window, which must not keep a closed tab in memory.</summary>
    private Page? FindOuterPage(Page page)
    {
        var outer = page.Root.FindOuterPage();
        return outer == ui.Pages[0] ? null : outer;
    }

    /// <summary>Finds the control of a page that gets the focus, or null while the page has none.</summary>
    /// <param name="page">Page of the last build.</param>
    /// <param name="wantsLastFocused">Whether to try <see cref="Page.LastFocused"/> first, and the first control of the page last.</param>
    private Control? FindTarget(Page page, bool wantsLastFocused)
    {
        if (wantsLastFocused && page.LastFocused is { } last)
        {
            if (CanFocus(last))
            {
                return last;
            }

            // In a blocked page inside, nothing takes the focus
            if (!last.IsBlocked)
            {
                // The page inside with that control can be gone
                page = FindBuiltPage(last.Page) ?? page;
            }
        }

        if (page.Main is PageNode mainPage)
        {
            return FindTarget(mainPage.Page, wantsLastFocused);
        }

        if (page.Main is Control main && CanFocus(main))
        {
            return main;
        }

        // The main control of a tab can come later, but a dialog has all controls from the start
        if (!wantsLastFocused || page.Main is Control { Dialog: null })
        {
            return null;
        }

        if (page == ui.Pages[0])
        {
            // The first control of the window is the menu bar, which only borrows the focus
            return null;
        }

        foreach (var node in ui.Nodes)
        {
            if (node is Control control && control.Page == page && IsStop(control))
            {
                return control;
            }
        }

        return null;
    }

    /// <summary>Finds the page itself or the closest one around that the last build contained. Null when the whole tab or dialog is gone.</summary>
    private Page? FindBuiltPage(Page? page)
    {
        while (page != null && !ui.IsBuilt(page.Root))
        {
            page = FindOuterPage(page);
        }

        return page;
    }

    /// <summary>Finds the closest node around that the last build contained, or null.</summary>
    private Node? FindBuilt(Node? node)
    {
        while (node != null && !ui.IsBuilt(node))
        {
            node = node.Parent;
        }

        return node;
    }

    private bool CanFocus(Control? control) => control is { TakesFocus: true } && ui.CanTakeInput(control);

    /// <summary>Whether Tab stops at a control. A scroll area is a stop only when no control inside can pass on unused keys.</summary>
    private bool IsStop(Control control)
    {
        if (!CanFocus(control))
        {
            return false;
        }

        return control is not ScrollArea area || !HasFocusableContent(area);
    }

    private bool HasFocusableContent(ScrollArea area)
    {
        foreach (var node in ui.Nodes)
        {
            if (node is not Control control || !CanFocus(control))
            {
                continue;
            }

            for (var around = Ui.FindArea(control); around != null; around = Ui.FindArea(around))
            {
                if (around == area)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Makes the tab or dialog around the focus request the focus again, before another dialog takes the focus.
    /// The outermost page keeps the request, because the pages inside can be gone by then.
    /// </summary>
    public void RequestReturn()
    {
        if (ContentStart is not Control { Page: { } page } control)
        {
            return;
        }

        // The focus can still be in a dialog that has just closed
        var isOnTop = control.Dialog == ui.Layers.TopDialog;

        while (FindOuterPage(page) is { } outer)
        {
            page = outer;
        }

        if (isOnTop && page.FocusRequest < LastMove)
        {
            // With the number of the last move, so that each pending request of another page is newer
            page.RequestLast(LastMove);
        }
    }

    /// <summary>Returns the focus from the menu bar or the opener of a menu to the control that had it before.</summary>
    public void Return()
    {
        if (!IsTemporary)
        {
            return;
        }

        Control?.IsFocused = false;
        Control = null;
        IsTemporary = false;
        Start = Before;
        Before = null;

        if (Start is Control before && CanFocus(before))
        {
            SetControl(before, isTemporary: false);
        }
    }

    /// <summary>
    /// Takes the focus from a control that was removed, disabled or hidden, or that takes no focus any more.
    /// Then gives the focus to the opener of the open menu, or to the page with the newest request.
    /// </summary>
    /// <param name="opener">Control that opened the menu, or null without a menu. The requests of pages wait until the menu closes.</param>
    /// <returns>Control that lost the focus and has a result for the next build, or null when done. Call again after that build.</returns>
    public Control? Update(Control? opener)
    {
        if (Control is { IsBlocked: true })
        {
            RequestReturn();
        }

        if (Control != null && !CanFocus(Control) && Lose() is { } removed)
        {
            if (ExpectsResult(removed))
            {
                return removed;
            }

            removed.Call(static (control, _) => control.ClearResult(), ui);

            if (ui.IsBuilt(removed.Page!.Root))
            {
                // Another build replaces the dropped text, which the disabled field still shows
                return removed;
            }
        }

        if (Start is Control { Page: { } startPage } && !ui.IsBuilt(startPage.Root) && FindBuiltPage(startPage) != null)
        {
            // Only a page inside of a tab is gone
            RequestReturn();
        }

        Start = FindBuilt(Start);
        LastInContent = FindBuilt(LastInContent);

        if (Before != null && !ui.IsBuilt(Before))
        {
            // The page can come back before the menu closes
            RequestReturn();
            Before = FindBuilt(Before);
        }

        if (ui.Layers.TopDialog?.Frame is { } frame && !IsInside(Start, frame))
        {
            Start = frame;
        }

        if (opener != null)
        {
            if (opener != Control)
            {
                if (Lose() is { } previous)
                {
                    return previous;
                }

                SetControl(opener, isTemporary: true);
            }

            return null;
        }

        // The requests of pages also wait for the menu bar
        if (Control != null && IsTemporary)
        {
            return null;
        }

        if (FindRequest() is not { } page)
        {
            return null;
        }

        var target = FindTarget(page, page.WantsLastFocused)!;
        var isMove = target != Control;

        if (isMove && Lose() is { } former)
        {
            return former;
        }

        LastMove = page.FocusRequest;
        page.FocusRequest = 0;

        var isReturn = page.WantsLastFocused && target == target.Page!.LastFocused;

        // Also without a move, because FocusMain has cleared LastFocused
        SetControl(target, isTemporary: false);

        // A text field that gets the focus back keeps the caret
        if (!isReturn)
        {
            target.Send(ui, new InputEvent { Kind = InputKind.FocusGained });

            // A page that has just opened shows from the start, also when its main control is further down
            if (IsKeyboardUsed && !page.WantsLastFocused)
            {
                ui.ScrollIntoView(target, isSmooth: true);
            }
        }

        return null;
    }

    /// <summary>
    /// Whether the last change of a control that has lost the focus goes to the view.
    /// Not when the view has removed, disabled or hidden only this control.
    /// </summary>
    private bool ExpectsResult(Control control)
    {
        var page = control.Page!;

        if (!ui.IsBuilt(page.Root))
        {
            return !page.DropsLastChange;
        }

        return control.IsInFold || control.IsHiddenByLayout || ui.Layers.IsOutOfReach(control);
    }

    /// <summary>Whether a page contains the focus, or gets it back when the open menu or dialogs close.</summary>
    public bool IsInPage(Page page) => IsInside(LastInContent, page.Root);

    /// <summary>Whether a node is a container or anywhere inside of it, as of the last build.</summary>
    public static bool IsInside(Node? node, Node container)
    {
        while (node != null && node != container)
        {
            node = node.Parent;
        }

        return node != null;
    }

    /// <summary>Finds the page with the newest request whose target can take the focus, or null. A newer request without such a target stays pending.</summary>
    private Page? FindRequest()
    {
        Page? newest = null;

        foreach (var page in ui.Pages)
        {
            // LastMove is 0 before the first move, as FocusRequest is without a request
            var isPending = page.FocusRequest > 0 && page.FocusRequest >= LastMove;
            var isNewest = newest == null || page.FocusRequest > newest.FocusRequest;

            if (isPending && isNewest && FindTarget(page, page.WantsLastFocused) != null)
            {
                newest = page;
            }
        }

        return newest;
    }

    /// <summary>
    /// Whether <see cref="Update"/> would now take the focus from <see cref="Control"/>, or fulfill the request of a page.
    /// Call after the layout, which can hide a control, and decides whether a scroll area takes the focus.
    /// </summary>
    /// <param name="opener">Control that opened the menu, or null without a menu.</param>
    public bool NeedsUpdate(Control? opener)
    {
        if (Control != null && !CanFocus(Control))
        {
            return true;
        }

        return opener == null && !IsTemporary && FindRequest() != null;
    }

    /// <summary>Moves the focus to the next or previous control in build order, and starts over after the last one. Call <see cref="Lose"/> first.</summary>
    /// <returns>Control with the focus, or null when no control takes the focus.</returns>
    public Control? Move(bool isBackwards)
    {
        var nodes = ui.Nodes;
        var step = isBackwards ? nodes.Length - 1 : 1;

        // The first node is the page of the window
        var index = Start == null ? 0 : nodes.IndexOf(Start);

        for (var i = 0; i < nodes.Length; i++)
        {
            index = (index + step) % nodes.Length;

            if (nodes[index] is Control control && IsStop(control))
            {
                Set(control);
                ui.ScrollIntoView(control, isSmooth: true);
                ui.Layers.Tooltip.FollowFocus(ui);
                control.Send(ui, new InputEvent { Kind = InputKind.FocusGained });
                break;
            }
        }

        return Control;
    }
}
