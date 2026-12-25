using System.Drawing;
using System.Threading;
using OpenTK.Graphics.OpenGL;
using Source2Viewer.Platform;
using Source2Viewer.UI.Base;
using ValveResourceFormat.CompiledShader;
using ValveResourceFormat.Renderer;

namespace Source2Viewer.Drawing;

/// <summary>
/// The pictures that go around between a viewer and the UI thread, which makes, shows and deletes them.
/// The viewer fills one after the other, and neither thread waits for the other one here.
/// </summary>
/// <param name="platform">The platform that lets the thread of the viewer sleep.</param>
/// <param name="uiQueue">Queue of the UI thread, which is woken when a picture is finished.</param>
/// <param name="viewerQueue">Queue of the viewer, which is woken when a picture can be filled.</param>
internal sealed class ViewerPictures(IPlatform platform, ThreadQueue uiQueue, ThreadQueue viewerQueue)
{
    /// <summary>Time between two looks at a fence.</summary>
    private static readonly TimeSpan FenceStep = TimeSpan.FromMilliseconds(0.2);

    /// <summary>Lock for <see cref="Empty"/>, <see cref="Filling"/> and <see cref="Finished"/>. Only the UI thread uses all other fields.</summary>
    private readonly Lock PicturesLock = new();

    /// <summary>Pictures that the viewer can fill once the GPU has reached their fence, or at once when that is 0.</summary>
    private readonly Queue<(RenderTexture Picture, nint Fence)> Empty = new();

    /// <summary>The picture that the viewer fills now.</summary>
    private RenderTexture? Filling;

    /// <summary>The newest picture that the UI thread has not taken yet.</summary>
    private RenderTexture? Finished;

    /// <summary>The picture before <see cref="Shown"/>. The GPU may still read it for the last frame of the UI.</summary>
    private RenderTexture? Replaced;

    /// <summary>How many pictures there are, wherever they are.</summary>
    private int PictureCount;

    /// <summary>Size of the view in pixels, or empty while the view is hidden.</summary>
    private Size Size;

    /// <summary>The picture that the UI draws, null before the first one. It has another size than the view for a moment after a resize.</summary>
    public RenderTexture? Shown { get; private set; }

    /// <summary>
    /// Whether the viewer begins its next frame only when the UI has taken the last one. Otherwise it never waits
    /// for the UI, and a newer picture takes the place of one that was not taken.
    /// </summary>
    public bool HasVerticalSync { get; set; } = true;

    /// <summary>Shows the newest picture that the viewer has finished, if there is one. Call on the UI thread before a frame.</summary>
    public void TakeNewest()
    {
        lock (PicturesLock)
        {
            if (Finished == null)
            {
                return;
            }

            Replaced = Shown;
            Shown = Finished;
            Finished = null;
        }

        // Giving the picture back after the frame would be too late, because the viewer may need it while the UI presents
        if (!HasVerticalSync)
        {
            GiveBack(Size);
        }
    }

    /// <summary>
    /// Gives the viewer the picture that is no longer shown, or a new one after a change of the size.
    /// Call on the UI thread after a frame, so that the GPU draws it before the next one of the viewer.
    /// </summary>
    /// <param name="viewSize">Size of the view in pixels. One without width or height leaves the last one.</param>
    public void GiveBack(Size viewSize)
    {
        if (viewSize.Width > 0 && viewSize.Height > 0)
        {
            Size = viewSize;
        }

        if (Size.IsEmpty)
        {
            return;
        }

        lock (PicturesLock)
        {
            var hasGiven = Replaced != null;

            if (Replaced != null)
            {
                Empty.Enqueue((Replaced, CreateFence()));
                Replaced = null;
            }

            DeleteUnusable();

            while (PictureCount < NeededPictures)
            {
                var picture = RenderTexture.Create(Size.Width, Size.Height, ImageFormat.RGBA8888, nameof(ViewerPictures));
                Empty.Enqueue((picture, CreateFence()));
                PictureCount++;
                hasGiven = true;
            }

            if (!hasGiven)
            {
                return;
            }

            // The viewer has another context, where a fence that was not flushed may never signal
            GL.Flush();
        }

        viewerQueue.Wake();
    }

    /// <summary>How many pictures there have to be: one to fill beside the shown one, and one more without vertical sync.</summary>
    private int NeededPictures => (Shown == null ? 0 : 1) + (HasVerticalSync ? 1 : 2);

    /// <summary>Deletes empty pictures of another size, and those that are too many.</summary>
    private void DeleteUnusable()
    {
        for (var i = Empty.Count; i > 0; i--)
        {
            var next = Empty.Dequeue();
            var hasSize = next.Picture.Width == Size.Width && next.Picture.Height == Size.Height;

            if (hasSize && PictureCount <= NeededPictures)
            {
                Empty.Enqueue(next);
            }
            else
            {
                Delete(next.Picture, next.Fence);
            }
        }
    }

    /// <summary>
    /// Deletes the pictures of a view that is hidden, so its viewer has nothing to draw into. Call on the UI thread in
    /// each frame, because one that the viewer fills comes back later.
    /// </summary>
    public void Hide()
    {
        Size = Size.Empty;

        lock (PicturesLock)
        {
            while (Empty.TryDequeue(out var next))
            {
                Delete(next.Picture, next.Fence);
            }

            Delete(Finished);
            Finished = null;
        }

        Delete(Shown);
        Shown = null;
        Delete(Replaced);
        Replaced = null;
    }

    /// <summary>Deletes all pictures. Call on the UI thread after the thread of the viewer has ended.</summary>
    public void Delete()
    {
        Hide();
        Delete(Filling);
        Filling = null;
    }

    private void Delete(RenderTexture? picture, nint fence = 0)
    {
        if (picture == null)
        {
            return;
        }

        picture.Delete();
        PictureCount--;

        // OpenGL ignores a fence of 0
        GL.DeleteSync(fence);
    }

    /// <summary>Takes a picture that the viewer has to fill next, and waits until the GPU doesn't need it any more.</summary>
    /// <param name="size">Size of the picture in pixels.</param>
    /// <returns>Whether there is a picture to fill. Otherwise the queue of the viewer is woken when there is.</returns>
    public bool TryBegin(out Size size)
    {
        (RenderTexture Picture, nint Fence) next;

        lock (PicturesLock)
        {
            if (!Empty.TryDequeue(out next))
            {
                size = default;
                return false;
            }

            Filling = next.Picture;
        }

        if (next.Fence != 0)
        {
            WaitAndDelete(next.Fence);
        }

        size = new Size(next.Picture.Width, next.Picture.Height);
        return true;
    }

    /// <summary>Copies the frame of the viewer into the picture of <see cref="TryBegin"/>, waits for the GPU, and hands it over.</summary>
    /// <param name="frame">The frame to copy, with the size of the picture, a single sample and the format RGBA8888.</param>
    public void Finish(Framebuffer frame)
    {
        var picture = Filling!;

        Copy(frame.Color!, picture, Point.Empty, new Size(picture.Width, picture.Height));
        WaitAndDelete(CreateFence());

        lock (PicturesLock)
        {
            if (Finished != null)
            {
                Empty.Enqueue((Finished, 0));
            }

            Finished = picture;
            Filling = null;
        }

        uiQueue.Wake();
    }

    /// <summary>Copies the upper left part of a texture, without stretching it.</summary>
    /// <param name="source">The texture to copy, with the format of <paramref name="target"/>.</param>
    /// <param name="target">The texture that changes.</param>
    /// <param name="place">Upper left corner in <paramref name="target"/>.</param>
    /// <param name="size">Size of the copied part in pixels.</param>
    internal static void Copy(RenderTexture source, RenderTexture target, Point place, Size size)
        => GL.CopyImageSubData(
            source.Handle, ImageTarget.Texture2D, 0, 0, 0, 0,
            target.Handle, ImageTarget.Texture2D, 0, place.X, place.Y, 0,
            size.Width, size.Height, 1);

    private static nint CreateFence() => GL.FenceSync(SyncCondition.SyncGpuCommandsComplete, WaitSyncFlags.None);

    private void WaitAndDelete(nint fence)
    {
        // Ask for the fence without waiting, because a driver that waits by itself can keep a processor core busy
        while (GL.ClientWaitSync(fence, ClientWaitSyncFlags.SyncFlushCommandsBit, 0) == WaitSyncStatus.TimeoutExpired)
        {
            platform.Delay(FenceStep);
        }

        GL.DeleteSync(fence);
    }
}
