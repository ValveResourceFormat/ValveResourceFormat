using System.Drawing;

namespace ValveResourceFormat.UI.Core;

/// <summary>Source of a picture for <c>ui.Viewport</c>, such as a viewer.</summary>
public interface IViewport
{
    /// <summary>Current picture, or null. Only the renderer of the <see cref="Drawing.DrawList"/> knows the type.</summary>
    object? Picture { get; }

    /// <summary>Size of <see cref="Picture"/> in pixels, or empty without a picture.</summary>
    Size PictureSize { get; }
}
