using System.Drawing;
using ValveResourceFormat.UI.Base;

namespace ValveResourceFormat.UI.Core;

/// <summary>
/// State of the controls in one view, kept while the page is hidden or moved to another window.
/// Pages never share a control, so the same view can show twice.
/// </summary>
public sealed class Page
{
    private readonly Action<Exception>? OnError;

    /// <summary>Owner of the background work of the controls, or null.</summary>
    internal JobOwner? Jobs { get; }

    /// <summary>Callback that builds the controls of the page, or null.</summary>
    internal Action<Ui>? Build { get; }

    /// <summary>Parent of all top level controls.</summary>
    internal PageNode Root { get; }

    /// <summary>Control or <see cref="PageNode"/> of <see cref="Ui.NextIsMain"/> in the last build of the page, or null.</summary>
    internal Node? Main { get; set; }

    /// <summary>Control of the page, or of a page inside, that had the focus last. Null for none.</summary>
    internal Control? LastFocused { get; set; }

    private readonly WeakReference<Control?> WeakFocusedBefore = new(null);

    /// <summary>Control of the page around that had the focus before a control of this page, or null. A weak reference, because the control can belong to a closed tab.</summary>
    internal Control? FocusedBefore
    {
        get => WeakFocusedBefore.TryGetTarget(out var control) ? control : null;
        set => WeakFocusedBefore.SetTarget(value);
    }

    /// <summary>Number of the last request to focus the page from <see cref="Focus.GetNextNumber"/>, or 0 without a pending request.</summary>
    internal long FocusRequest { get; set; }

    /// <summary>Whether <see cref="FocusRequest"/> is from <see cref="FocusLast"/> and not from <see cref="FocusMain"/>.</summary>
    internal bool WantsLastFocused { get; private set; }

    /// <summary>Menu from <see cref="OpenMenu"/> that opens before the next build, or null.</summary>
    internal ShownMenu? RequestedMenu { get; set; }

    /// <summary>Whether <see cref="Build"/> is not called again once the page is gone, as after the cancel of a dialog.</summary>
    internal bool DropsLastChange { get; set; }

    /// <summary>Whether an error interrupted the page since the start of its last build.</summary>
    internal bool HasFailed { get; set; }

    /// <summary>Error of the page after the callback has already got an earlier one, or null.</summary>
    internal Exception? RepeatedError { get; private set; }

    /// <summary>Whether the callback has got an error.</summary>
    private bool HasReported;

    /// <param name="build">
    /// Callback that builds the controls of the page. Called once more, out of sight, after a page with the focused or dragged control is gone.
    /// That build returns the last change of the control, which is lost without a callback.
    /// </param>
    /// <param name="onError">
    /// Callback for an error of a build, layout, painting or input. The window is built again after that.
    /// Has to replace the page, or the next error is thrown.
    /// Without a callback, the page around gets the error, or it is thrown.
    /// </param>
    /// <param name="jobs">Owner of the background work of the controls, or null for a page whose controls start none.</param>
    public Page(Action<Ui>? build = null, Action<Exception>? onError = null, JobOwner? jobs = null)
    {
        Build = build;
        OnError = onError;
        Jobs = jobs;
        Root = new PageNode(this);
    }

    /// <summary>
    /// Moves the focus to the main control with the next build that contains it. A field also selects the whole text.
    /// A later move of the focus cancels the request.
    /// </summary>
    public void FocusMain()
    {
        // The page can be hidden before the next build, and must not return to the old control
        var last = LastFocused;

        for (var page = this; page != null && page.LastFocused == last; page = page.Root.FindOuterPage())
        {
            page.LastFocused = null;
        }

        WantsLastFocused = false;
        FocusRequest = Focus.GetNextNumber();
    }

    /// <summary>
    /// Moves the focus to the control that had it last, else to the main control, else to the first one.
    /// Waits for a build with such a control. A later move of the focus cancels the request.
    /// </summary>
    public void FocusLast() => RequestLast(Focus.GetNextNumber());

    /// <summary>Moves the focus back to the control of the page around that had the focus before this page. When that is gone, to the main control there.</summary>
    public void ReturnFocus()
    {
        var around = Root.FindOuterPage()!;
        around.LastFocused = FocusedBefore;
        around.FocusLast();
    }

    /// <summary>
    /// Lets the page around remember the control that had the focus before this page. Call before the page goes away.
    /// That control then gets the focus back from the page. A focus elsewhere stays.
    /// </summary>
    public void LeaveFocus()
    {
        if (Root.FindOuterPage() is { } around && around.LastFocused?.Page == this)
        {
            around.LastFocused = FocusedBefore;
        }
    }

    /// <summary>Requests the focus as <see cref="FocusLast"/> does, with the number of the request.</summary>
    internal void RequestLast(long number)
    {
        WantsLastFocused = true;
        FocusRequest = number;
    }

    /// <summary>Opens a context menu, in place of any other menu.</summary>
    /// <param name="opener">Control of the page that builds the menu while <see cref="Ui.GetMenu"/> returns it.</param>
    /// <param name="anchor">Place in pixels of the window that the menu opens beside. Empty at the pointer.</param>
    /// <param name="isByKey">Whether a key opens the menu, which starts with the first item chosen.</param>
    /// <param name="target">Object that the menu is for, or null.</param>
    internal void OpenMenu(Control opener, Rectangle anchor, bool isByKey, object? target = null)
        => RequestedMenu = new ShownMenu(opener, isByKey, anchor, target);

    /// <summary>Requests the focus after the page was selected, as <see cref="FocusLast"/> does.</summary>
    /// <param name="movesFocus">Whether the page gets the focus. False cancels an earlier request, which may still wait for the content.</param>
    public void OnSelected(bool movesFocus)
    {
        if (movesFocus)
        {
            FocusLast();
        }
        else
        {
            FocusRequest = 0;
        }
    }

    /// <summary>
    /// Creates a page in place of this one, with the same <see cref="Jobs"/> and a pending request for the focus.
    /// Errors go to the page around, because the callback for errors usually calls the method.
    /// </summary>
    /// <param name="build">Callback that builds the controls of the new page.</param>
    public Page Replace(Action<Ui> build) => new(build, jobs: Jobs) { FocusRequest = FocusRequest, WantsLastFocused = WantsLastFocused };

    /// <summary>Passes an error to the callback of the page, or of the closest page around with one.</summary>
    /// <returns>False without a callback.</returns>
    internal bool TryHandle(Exception error)
    {
        if (OnError == null)
        {
            return Root.FindOuterPage()?.TryHandle(error) ?? false;
        }

        // Further errors of the same build only follow from the first one
        if (!HasFailed)
        {
            HasFailed = true;
            RepeatedError = HasReported ? error : null;
            HasReported = true;
            OnError(error);
        }

        return true;
    }
}
