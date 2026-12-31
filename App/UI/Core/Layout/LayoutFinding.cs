#if DEBUG
using System.Drawing;

namespace ValveResourceFormat.UI.Core;

/// <summary>Box that looks like a mistake in the layout.</summary>
/// <param name="Box">Description of the box.</param>
/// <param name="MissingSize">Width and height in pixels that the content lacks, or empty for a missing name and a cut placeholder.</param>
public readonly record struct LayoutFinding(LayoutBox Box, Size MissingSize);
#endif
