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

    public bool IsWindowActive { get; set; } = true;

    /// <summary>Whether a control shows the focus ring.</summary>
    public bool HasRing(Control control) => control == Control && IsKeyboardUsed && IsWindowActive;

    /// <summary>Gets a number for a focus move or request, higher than all before.</summary>
    public static long GetNextNumber() => Interlocked.Increment(ref LastNumber);

    /// <summary>Moves the focus to a control, and cancels the pending requests of <see cref="Page.FocusMain"/>.</summary>
    public void Set(Control control)
    {
        LastMove = GetNextNumber();
        SetControl(control);
    }

    private void SetControl(Control control)
    {
        if (control != Control)
        {
            Control = control;
            Start = control;
            IsSpaceHeld = false;
        }
    }

    /// <summary>Takes the focus from a removed or disabled control, and gives the focus to the page with the newest request.</summary>
    public void Update()
    {
        if (Control != null && !ui.CanTakeInput(Control))
        {
            Control = null;
            IsSpaceHeld = false;
        }

        while (Start != null && !ui.IsBuilt(Start))
        {
            Start = Start.Parent;
        }

        foreach (var page in ui.Pages)
        {
            if (page.FocusRequest > LastMove && page.Main != null && ui.CanTakeInput(page.Main))
            {
                LastMove = page.FocusRequest;
                page.FocusRequest = 0;
                SetControl(page.Main);
            }
        }
    }

    /// <summary>Moves the focus to the next or previous control in build order, and starts over after the last one.</summary>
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

            if (nodes[index] is Control { IsInteractive: true, IsEnabled: true } control)
            {
                Set(control);
                break;
            }
        }

        return Control;
    }
}
