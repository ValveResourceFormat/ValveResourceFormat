namespace Source2Viewer.UI.Core;

/// <summary>
/// The controls of one view, with their state. Belongs to whatever is shown, hidden or moved on its own, and never
/// shares a control with another page, so the same view can show twice.
/// </summary>
public sealed class Page
{
    /// <summary>Parent of all controls that are not inside of another one.</summary>
    internal Node Root { get; } = new();
}
