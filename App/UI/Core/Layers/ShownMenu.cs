using System.Drawing;

namespace ValveResourceFormat.UI.Core;

/// <summary>Open menu of the menu bar, or open context menu.</summary>
/// <param name="Opener">Title of the menu, or control that the context menu belongs to.</param>
/// <param name="IsByKey">Whether a key opened the menu, which starts with the first item chosen.</param>
/// <param name="Anchor">Place in pixels of the window that a context menu opens beside, or null for the title.</param>
/// <param name="Target">Object that a context menu was opened for, or null.</param>
internal sealed record ShownMenu(Control Opener, bool IsByKey, Rectangle? Anchor = null, object? Target = null)
{
    /// <summary>Whether the last build no longer had <see cref="Target"/>, which closes the menu.</summary>
    public bool IsTargetGone { get; set; }
}
