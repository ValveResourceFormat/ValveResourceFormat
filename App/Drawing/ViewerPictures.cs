using System.Diagnostics;
using System.Drawing;
using System.Threading;
using OpenTK.Graphics.OpenGL;
using ValveResourceFormat.App.Platform;
using ValveResourceFormat.CompiledShader;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Drawing;

/// <summary>
/// Pictures that a viewer fills and the UI thread shows, without either thread blocking the other.
/// The UI thread creates and deletes all pictures, and tells the viewer whether the view shows, runs and is heard.
/// </summary>
/// <param name="platform">Platform that lets the viewer thread sleep.</param>
/// <param name="uiQueue">Queue of the UI thread, woken when a picture is finished.</param>
/// <param name="viewerQueue">Queue of the viewer, woken when a picture can be filled.</param>
internal sealed class ViewerPictures(IPlatform platform, ThreadQueue uiQueue, ThreadQueue viewerQueue) : IViewport
{
    /// <summary>Time between two polls of a fence.</summary>
    private static readonly TimeSpan FenceStep = TimeSpan.FromMilliseconds(0.2);

    /// <summary>Lock for <see cref="Empty"/>, <see cref="EmptyScale"/>, <see cref="Filling"/> and <see cref="Finished"/>. All other fields are UI thread only.</summary>
    private readonly Lock PicturesLock = new();

    /// <summary>Pictures for the viewer to fill, each with the fence to wait for, or 0.</summary>
    private readonly Queue<(RenderTexture Picture, nint Fence)> Empty = new();

    /// <summary>Scale of the display for the pictures in <see cref="Empty"/>.</summary>
    private float EmptyScale = 1f;

    private RenderTexture? Filling;

    /// <summary>Newest picture that the UI thread has not taken yet.</summary>
    private RenderTexture? Finished;

    /// <summary>Picture before <see cref="Shown"/>, which the GPU may still read for the last UI frame.</summary>
    private RenderTexture? Replaced;

    /// <summary>Number of existing pictures, in all states.</summary>
    private int PictureCount;

    /// <summary>Size of the view in pixels, or empty while the view is hidden.</summary>
    private Size Size;

    /// <summary>Scale of the display, 1 for 100%. Reaches the viewer with the next <see cref="GiveBack"/>, and so together with a new size. UI thread only.</summary>
    public float WantedScale { get; set; } = 1f;

    /// <summary>Scale of the display for the picture from <see cref="TryBegin"/>. Viewer thread only.</summary>
    public float Scale { get; private set; } = 1f;

    /// <summary>Whether the view is hidden or never showed. Any thread can read the value.</summary>
    public bool IsHidden
    {
        get => Volatile.Read(ref field);
        private set
        {
            if (value != field)
            {
                Volatile.Write(ref field, value);

                // A viewer without a free picture sleeps, and a tool can wait for its frames
                viewerQueue.Wake();
            }
        }
    } = true;

    /// <summary>
    /// Timestamp since when the view shows in the active window, or 0 while hidden or paused.
    /// Any thread can read the value.
    /// </summary>
    public long RunningSince
    {
        get => Volatile.Read(ref field);
        private set => Volatile.Write(ref field, value);
    }

    /// <summary>Whether the sound of the view is heard. Any thread can read the value.</summary>
    public bool IsHeard
    {
        get => Volatile.Read(ref field);
        private set => Volatile.Write(ref field, value);
    }

    /// <summary>Whether the view shows no picture of its size. Any thread can read the value.</summary>
    public bool NeedsPicture
    {
        get => Volatile.Read(ref field);
        private set => Volatile.Write(ref field, value);
    }

    /// <summary>Callback for when the view is no longer heard, called on the UI thread.</summary>
    public Action? Silenced { get; init; }

    /// <summary>Whether <see cref="Delete()"/> was called. A view can still show the viewport, without a picture.</summary>
    private bool IsDeleted;

    /// <summary>Picture that the UI draws, or null before the first one. Lags behind the size of the view after a resize.</summary>
    public RenderTexture? Shown { get; private set; }

    object? IViewport.Picture => Shown;

    Size IViewport.PictureSize => Shown == null ? Size.Empty : new Size(Shown.Width, Shown.Height);

    /// <summary>
    /// Whether the viewer waits until the UI has taken the last picture.
    /// Otherwise a newer picture replaces one that was not taken.
    /// </summary>
    public bool HasVerticalSync { get; set; } = true;

    /// <summary>Tells the viewer whether its time runs. Call on the UI thread in each frame.</summary>
    /// <param name="isRunning">Whether the view shows in the active window.</param>
    /// <param name="isHeard">Whether a running view has the focus.</param>
    public void SetRunning(bool isRunning, bool isHeard)
    {
        if (isRunning == (RunningSince != 0) && isHeard == IsHeard)
        {
            return;
        }

        if (!isRunning)
        {
            RunningSince = 0;
        }
        else if (RunningSince == 0)
        {
            RunningSince = Stopwatch.GetTimestamp();
        }

        IsHeard = isHeard;

        if (!isHeard)
        {
            Silenced?.Invoke();
        }

        viewerQueue.Wake();
    }

    /// <summary>Shows the newest finished picture, if there is one. Does nothing while a replaced picture waits for <see cref="GiveBack"/>. UI thread only.</summary>
    public void TakeNewest()
    {
        lock (PicturesLock)
        {
            if (Finished == null || Replaced != null)
            {
                return;
            }

            Replaced = Shown;
            Shown = Finished;
            Finished = null;
        }

        // Don't wait for the end of the frame, because the viewer may need the picture while the UI presents
        if (!HasVerticalSync)
        {
            GiveBack(Size);
        }
    }

    /// <summary>
    /// Returns the replaced picture to the viewer, and creates missing pictures of the current size.
    /// Call on the UI thread after a frame, so that the GPU draws the UI before the viewer.
    /// </summary>
    /// <param name="viewSize">Size of the view in pixels, or empty while the view is hidden.</param>
    public void GiveBack(Size viewSize)
    {
        Size = viewSize;
        NeedsPicture = ((IViewport)this).PictureSize != Size;
        IsHidden = viewSize.IsEmpty;

        if (Size.IsEmpty || IsDeleted)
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

            if (EmptyScale != WantedScale)
            {
                EmptyScale = WantedScale;

                // Ask for a frame, because a picture that rests waits for work
                viewerQueue.Post(static () => { });
            }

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

            // An unflushed fence may never signal in the context of the viewer
            GL.Flush();
        }

        viewerQueue.Wake();
    }

    /// <summary>Number of pictures to keep: the shown one, one to fill, and one more without vertical sync.</summary>
    private int NeededPictures => (Shown == null ? 0 : 1) + (HasVerticalSync ? 1 : 2);

    /// <summary>Deletes empty pictures of another size, and any above <see cref="NeededPictures"/>.</summary>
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
    /// Deletes the pictures of a hidden view, which stops the viewer from drawing.
    /// Call on the UI thread in each frame, because the viewer may still finish a picture.
    /// </summary>
    public void Hide()
    {
        Size = Size.Empty;
        IsHidden = true;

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

    /// <summary>Deletes all pictures. Call on the UI thread after the viewer thread has ended.</summary>
    public void Delete()
    {
        IsDeleted = true;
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

    /// <summary>Takes the next picture to fill, and waits until the GPU has finished reading from the picture.</summary>
    /// <param name="size">Size of the picture in pixels.</param>
    /// <returns>False without a free picture. The queue of the viewer is woken when there is one.</returns>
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
            Scale = EmptyScale;
        }

        if (next.Fence != 0)
        {
            WaitAndDelete(next.Fence);
        }

        size = new Size(next.Picture.Width, next.Picture.Height);
        return true;
    }

    /// <summary>Copies a frame into the picture from <see cref="TryBegin"/>, and wakes the UI thread. Without a picture, only waits for the GPU.</summary>
    /// <param name="frame">Frame to copy, with the size of the picture, a single sample and the format RGBA8888.</param>
    public void Finish(Framebuffer frame)
    {
        if (Filling is not { } picture)
        {
            // A frame of a hidden view for a tool
            WaitAndDelete(CreateFence());
            return;
        }

        GL.CopyImageSubData(
            frame.Color!.Handle, ImageTarget.Texture2D, 0, 0, 0, 0,
            picture.Handle, ImageTarget.Texture2D, 0, 0, 0, 0,
            picture.Width, picture.Height, 1);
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

    private static nint CreateFence() => GL.FenceSync(SyncCondition.SyncGpuCommandsComplete, WaitSyncFlags.None);

    private void WaitAndDelete(nint fence)
    {
        // Poll with a timeout of 0, because a driver can keep a processor core busy while waiting
        while (GL.ClientWaitSync(fence, ClientWaitSyncFlags.SyncFlushCommandsBit, 0) == WaitSyncStatus.TimeoutExpired)
        {
            platform.Delay(FenceStep);
        }

        GL.DeleteSync(fence);
    }
}
