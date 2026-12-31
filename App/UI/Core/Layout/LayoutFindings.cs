#if DEBUG
namespace ValveResourceFormat.UI.Core;

/// <summary>Result of <see cref="UiWindow.CheckLayout"/>. The content comes first, then the dialogs and the open menu.</summary>
/// <param name="Unnamed">Controls that take input and have no name.</param>
/// <param name="ReachingOut">Boxes that reach out of the box around, or over its padding. Of several that push each other out of a row or column, only the furthest one.</param>
/// <param name="Unreadable">Texts that are too high for their place or have no width left. A box without a width stands for all texts inside.</param>
/// <param name="Shortened">Texts that are cut with "...".</param>
public sealed record LayoutFindings(List<LayoutFinding> Unnamed, List<LayoutFinding> ReachingOut, List<LayoutFinding> Unreadable, List<LayoutFinding> Shortened);
#endif
