using System.Drawing;

namespace ValveResourceFormat.App.Platform;

/// <summary>Place and state of a window.</summary>
/// <param name="Bounds">
/// Place while the window is neither maximized, minimized nor snapped.
/// On Windows in pixels relative to the work area, frame included. On Linux in the units of SDL, without the frame.
/// </param>
/// <param name="IsMaximized">Whether the window is maximized, or was before being minimized.</param>
internal readonly record struct WindowPlacement(Rectangle Bounds, bool IsMaximized);
