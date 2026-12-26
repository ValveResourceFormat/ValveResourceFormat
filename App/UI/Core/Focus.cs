using System.Threading;

namespace Source2Viewer.UI.Core;

/// <summary>Keyboard focus of a <see cref="UiWindow"/>. Moves by a mouse press, by Tab, and by <see cref="Page.FocusMain"/>.</summary>
/// <param name="ui">Builder of the window, with the controls of the last build.</param>
internal sealed class Focus(Ui ui)
{
    /// <summary>Last result of <see cref="GetNextNumber"/>. Shared by all windows, because a page can move to another window.</summary>
    private static long LastNumber;

    /// <summary>Number of the last focus move. Older requests of <see cref="Page.FocusMain"/> are cancelled.</summary>
    private long LastMove;

    /// <summary>
    /// Node from which Tab continues, or null for the start of the window.
    /// Usually <see cref="Control"/>, or the closest remaining parent after that control was removed.
    /// </summary>
    private Node? Start;

    /// <summary>Control that gets the keys, or null.</summary>
    public Control? Control { get; private set; }

    /// <summary>Whether Space is held since a press on <see cref="Control"/>.</summary>
    public bool IsSpaceHeld { get; set; }

    /// <summary>Whether the last press was a key and not a mouse button, which shows the focus ring.</summary>
    public bool IsKeyboardUsed { get; set; }

    /// <summary>Whether a control shows the focus ring. Controls that take text also show the ring after a mouse press.</summary>
    public bool HasRing(Control control)
    {
        var isShown = IsKeyboardUsed || control.CaretPlace != null;
        return control == Control && isShown && ui.IsWindowActive;
    }

    /// <summary>Gets a number for a focus move or request, higher than all before.</summary>
    public static long GetNextNumber() => Interlocked.Increment(ref LastNumber);

    /// <summary>Moves the focus to a control, and cancels the pending requests of <see cref="Page.FocusMain"/>. Call <see cref="Lose"/> first.</summary>
    public void Set(Control control)
    {
        LastMove = GetNextNumber();
        SetControl(control);
    }

    private void SetControl(Control control)
    {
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

        return control.OnInput(ui, new InputEvent { Kind = InputKind.FocusLost }) ? control : null;
    }

    /// <summary>Takes the focus from a removed, disabled or hidden control. Then gives the focus to the page with the newest request.</summary>
    /// <returns>Control with a result for the next build, or null when done. Call again after that build.</returns>
    public Control? Update()
    {
        if (Control != null && !ui.CanTakeInput(Control) && Lose() is { } removed)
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

        foreach (var page in ui.Pages)
        {
            if (page.FocusRequest > LastMove && page.Main != null && ui.CanTakeInput(page.Main))
            {
                var isMove = page.Main != Control;

                if (isMove && Lose() is { } previous)
                {
                    return previous;
                }

                LastMove = page.FocusRequest;
                page.FocusRequest = 0;

                if (isMove)
                {
                    SetControl(page.Main);

                    if (page.Main.OnInput(ui, new InputEvent { Kind = InputKind.FocusGained }))
                    {
                        return page.Main;
                    }
                }
            }
        }

        return null;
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

            if (nodes[index] is Control { IsInteractive: true } control && ui.CanTakeInput(control))
            {
                Set(control);
                control.OnInput(ui, new InputEvent { Kind = InputKind.FocusGained });
                break;
            }
        }

        return Control;
    }
}
