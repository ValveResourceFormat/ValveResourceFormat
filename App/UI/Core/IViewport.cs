using System.Drawing;

namespace Source2Viewer.UI.Core;

/// <summary>What <c>ui.Viewport</c> shows: a picture that somebody else draws, such as a viewer.</summary>
public interface IViewport
{
    /// <summary>The picture that shows now, or null while there is none. Its type is known only to the renderer that draws the <see cref="Drawing.DrawList"/>.</summary>
    object? Picture { get; }

    /// <summary>Size of <see cref="Picture"/> in pixels, or empty while there is none.</summary>
    Size PictureSize { get; }
}
