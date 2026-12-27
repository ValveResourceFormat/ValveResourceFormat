#if DEBUG
namespace ValveResourceFormat.UI.Core;

/// <summary>Result of <see cref="UiWindow.InspectLayout(ControlEntry)"/>.</summary>
/// <param name="Box">Inspected box.</param>
/// <param name="Around">Boxes around <paramref name="Box"/>, from the closest one to the window.</param>
/// <param name="Children">Boxes directly inside of <paramref name="Box"/>, in build order.</param>
public sealed record LayoutInspection(LayoutBox Box, List<LayoutBox> Around, List<LayoutBox> Children);
#endif
