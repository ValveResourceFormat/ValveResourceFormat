using SkiaSharp;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Picture that a <see cref="GLTextureViewer"/> needs and a job creates. Each change makes another request.</summary>
/// <param name="title">Title of the job.</param>
/// <param name="create">Callback that returns the picture, for any thread.</param>
internal sealed class PictureRequest(string title, Func<SKBitmap> create)
{
    public string Title => title;

    public Func<SKBitmap> Create => create;

    /// <summary>Zoom for the drawing of a vector image, or 0 for a decoded texture.</summary>
    public float Zoom { get; init; }
}
