using System.Drawing;

namespace ValveResourceFormat.UI.Core;

/// <summary>
/// State of the controls in one view, kept while the page is hidden or moved to another window.
/// Pages never share a control, so the same view can show twice.
/// </summary>
/// <param name="build">
/// Callback that builds the controls of the page. Called once more, out of sight, after a page with the focus is gone.
/// That build returns the last change of the focused control, which is lost without a callback.
/// </param>
/// <param name="onError">
/// Callback for an error while the page is built, laid out or painted, or while a control takes input.
/// The window is built again after the callback, which has to replace the page. Without a callback, the error is thrown.
/// </param>
public sealed class Page(Action<Ui>? build = null, Action<Exception>? onError = null)
{
    /// <summary>Callback that builds the controls of the page, or null.</summary>
    internal Action<Ui>? Build { get; } = build;

    /// <summary>Parent of all top level controls.</summary>
    internal Node Root { get; } = new();

    /// <summary>Control of the last <see cref="Ui.NextIsMain"/>, or null.</summary>
    internal Control? Main { get; set; }

    /// <summary>Control of the page that had the focus last, or null.</summary>
    internal Control? LastFocused { get; set; }

    /// <summary>Number of the last request to focus the page from <see cref="Focus.GetNextNumber"/>, or 0 without a pending request.</summary>
    internal long FocusRequest { get; set; }

    /// <summary>Whether <see cref="FocusRequest"/> is from <see cref="FocusLast"/> and not from <see cref="FocusMain"/>.</summary>
    internal bool WantsLastFocused { get; private set; }

    /// <summary>Menu from <see cref="OpenMenu"/> that opens before the next build, or null.</summary>
    internal ShownMenu? RequestedMenu { get; set; }

    /// <summary>Whether an error interrupted the page since the start of its last build.</summary>
    internal bool HasFailed { get; set; }

    /// <summary>Moves the focus to the main control in the next build that contains the control. A later move of the focus cancels the request.</summary>
    public void FocusMain()
    {
        WantsLastFocused = false;
        FocusRequest = Focus.GetNextNumber();
    }

    /// <summary>
    /// Moves the focus to the control that had it last, else to the main control, else to the first one.
    /// Waits for a build with such a control. A later move of the focus cancels the request.
    /// </summary>
    public void FocusLast()
    {
        WantsLastFocused = true;
        FocusRequest = Focus.GetNextNumber();
    }

    /// <summary>Opens a context menu, in place of any other menu.</summary>
    /// <param name="opener">Control of the page that builds the menu while <see cref="Ui.GetMenu"/> returns it.</param>
    /// <param name="anchor">Place in pixels of the window that the menu opens beside. Empty at the pointer.</param>
    /// <param name="isByKey">Whether a key opens the menu, which starts with the first item chosen.</param>
    /// <param name="target">Object that the menu is for, or null.</param>
    internal void OpenMenu(Control opener, Rectangle anchor, bool isByKey, object? target = null)
        => RequestedMenu = new ShownMenu(opener, isByKey, anchor, target);

    /// <summary>Cancels a pending request for the focus.</summary>
    public void CancelFocus() => FocusRequest = 0;

    /// <summary>Creates a page in place of this one, which takes over a pending request for the focus.</summary>
    /// <param name="build">Callback that builds the controls of the new page.</param>
    public Page Replace(Action<Ui> build) => new(build) { FocusRequest = FocusRequest, WantsLastFocused = WantsLastFocused };

    /// <summary>Passes an error to the callback of the page.</summary>
    /// <returns>False without a callback.</returns>
    internal bool TryHandle(Exception error)
    {
        if (onError == null)
        {
            return false;
        }

        // Further errors of the same build only follow from the first one
        if (!HasFailed)
        {
            HasFailed = true;
            onError(error);
        }

        return true;
    }
}
