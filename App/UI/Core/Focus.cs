using System.Threading;

namespace ValveResourceFormat.UI.Core;

/// <summary>Keyboard focus of a <see cref="UiWindow"/>. Moves by a mouse press, by Tab, and by a request of a <see cref="Page"/>.</summary>
/// <param name="ui">Builder of the window, with the controls of the last build.</param>
internal sealed class Focus(Ui ui)
{
    /// <summary>Last result of <see cref="GetNextNumber"/>. Shared by all windows, because a page can move to another window.</summary>
    private static long LastNumber;

    /// <summary>Number of the last focus move. Every <see cref="Page.FocusRequest"/> with a lower number is cancelled.</summary>
    private long LastMove;

    /// <summary>
    /// Node from which Tab continues, or null for the start of the window.
    /// Usually <see cref="Control"/>, or the closest remaining parent after that control was removed.
    /// </summary>
    public Node? Start { get; private set; }

    /// <summary>Whether <see cref="Control"/> has the focus only for the menu bar or a menu, until <see cref="Return"/>.</summary>
    private bool IsTemporary;

    /// <summary>Value of <see cref="Start"/> before the focus became temporary, or null.</summary>
    private Node? Before;

    /// <summary>Control that gets the keys, or null.</summary>
    public Control? Control { get; private set; }

    /// <summary>Whether Space is held since a press on <see cref="Control"/>.</summary>
    public bool IsSpaceHeld { get; set; }

    /// <summary>Whether the last press was a key and not a mouse button, which shows the focus ring.</summary>
    public bool IsKeyboardUsed { get; set; }

    /// <summary>Whether a control shows the focus ring. Controls that take text also show the ring after a mouse press.</summary>
    public bool HasRing(Control control)
    {
        var isShown = control.CaretPlace != null || (IsKeyboardUsed && !IsTemporary);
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
            control.Page!.LastFocused = control;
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

    /// <summary>Finds the control for <see cref="Page.FocusRequest"/>, or null while the page has none.</summary>
    private Control? FindTarget(Page page)
    {
        if (page.WantsLastFocused && CanFocus(page.LastFocused))
        {
            return page.LastFocused;
        }

        if (page.Main != null || !page.WantsLastFocused)
        {
            return CanFocus(page.Main) ? page.Main : null;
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
    /// <returns>Control with a result for the next build, or null when done. Call again after that build.</returns>
    public Control? Update(Control? opener)
    {
        if (Control != null && !CanFocus(Control) && Lose() is { } removed)
        {
            if (!ui.IsBuilt(removed.Page!.Root))
            {
                return removed;
            }

            // The view has removed, disabled or hidden only this control, and expects no more results
            removed.ClearResult();
        }

        while (Start != null && !ui.IsBuilt(Start))
        {
            Start = Start.Parent;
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

        foreach (var page in ui.Pages)
        {
            if (page.FocusRequest > LastMove && FindTarget(page) is { } target)
            {
                var isMove = target != Control;

                if (isMove && Lose() is { } previous)
                {
                    return previous;
                }

                LastMove = page.FocusRequest;
                page.FocusRequest = 0;

                if (isMove)
                {
                    var isReturn = page.WantsLastFocused && target == page.LastFocused;
                    SetControl(target, isTemporary: false);

                    if (!isReturn && IsKeyboardUsed)
                    {
                        ui.ScrollIntoView(target, isSmooth: true);
                    }

                    // A text field that gets the focus back keeps the caret
                    if (!isReturn && target.Send(ui, new InputEvent { Kind = InputKind.FocusGained }))
                    {
                        return target;
                    }
                }
            }
        }

        return null;
    }

    /// <summary>Whether a page has a request that <see cref="Update"/> can fulfill now. Call after the layout, which decides whether a scroll area takes the focus.</summary>
    /// <param name="opener">Control that opened the menu, or null without a menu.</param>
    public bool HasNewTarget(Control? opener)
    {
        if (opener != null || IsTemporary)
        {
            return false;
        }

        foreach (var page in ui.Pages)
        {
            if (page.FocusRequest > LastMove && FindTarget(page) != null)
            {
                return true;
            }
        }

        return false;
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
