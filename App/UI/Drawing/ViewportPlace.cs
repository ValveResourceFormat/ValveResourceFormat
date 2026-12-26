using System.Drawing;
using Source2Viewer.UI.Core;

namespace Source2Viewer.UI.Drawing;

/// <summary>A viewport that shows in a window, also while it has no picture yet.</summary>
/// <param name="Viewport">Owner of the picture.</param>
/// <param name="Place">Place in the window in pixels, whose size the next picture should have.</param>
/// <param name="PictureSize">Size in pixels of the picture that shows, or empty without one.</param>
public readonly record struct ViewportPlace(IViewport Viewport, Rectangle Place, Size PictureSize);
