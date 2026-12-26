namespace Source2Viewer.UI.Core;

/// <summary>
/// State of the controls in one view, kept while the page is hidden or moved to another window.
/// Pages never share a control, so the same view can show twice.
/// </summary>
public sealed class Page
{
    /// <summary>Parent of all top level controls.</summary>
    internal Node Root { get; } = new();
}
