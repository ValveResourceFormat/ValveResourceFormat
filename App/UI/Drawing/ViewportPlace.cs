using System.Drawing;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.UI.Drawing;

/// <summary>Viewport shown in a window, even before the first picture.</summary>
/// <param name="Viewport">Owner of the picture.</param>
/// <param name="Place">Place in pixels of the window, with the size for the next picture.</param>
/// <param name="PictureSize">Size of the shown picture in pixels, or empty without a picture.</param>
public readonly record struct ViewportPlace(IViewport Viewport, Rectangle Place, Size PictureSize);
