namespace Source2Viewer.UI.Core;

/// <summary>
/// State of the controls in one view, kept while the page is hidden or moved to another window.
/// Pages never share a control, so the same view can show twice.
/// </summary>
/// <param name="build">
/// Callback that builds the controls of the page. Called once more, out of sight, after a page with the focus is gone.
/// That build returns the last change of the focused control, which is lost without a callback.
/// </param>
public sealed class Page(Action<Ui>? build = null)
{
    /// <summary>Callback that builds the controls of the page, or null.</summary>
    internal Action<Ui>? Build { get; } = build;

    /// <summary>Parent of all top level controls.</summary>
    internal Node Root { get; } = new();

    /// <summary>Control of the last <see cref="Ui.NextIsMain"/>, or null.</summary>
    internal Control? Main { get; set; }

    /// <summary>Number of the last <see cref="FocusMain"/> from <see cref="Focus.GetNextNumber"/>, or 0 without a pending request.</summary>
    internal long FocusRequest { get; set; }

    /// <summary>Moves the focus to the main control in the next build that contains the control. A later move of the focus cancels the request.</summary>
    public void FocusMain() => FocusRequest = Focus.GetNextNumber();
}
