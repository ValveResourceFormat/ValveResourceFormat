#if DEBUG
using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using SkiaSharp;
using ValveResourceFormat.Renderer.Materials;

namespace ValveResourceFormat.App.Drawing;

/// <summary>Frames for the tools of the automation server. Viewer thread only.</summary>
partial class GLBaseControl
{
    /// <param name="count">Number of frames to draw.</param>
    /// <param name="size">Size of the frames in pixels while the view is hidden.</param>
    /// <param name="finish">Callback right after the last frame.</param>
    private sealed class FrameRequest(int count, Size size, Action finish)
    {
        public int Remaining = count;
        public readonly Size Size = size;
        public readonly Action Finish = finish;
    }

    /// <summary>Frames that the running tool waits for, or null.</summary>
    private FrameRequest? Request;

    /// <summary>Size of the last frame in pixels, or empty before the first one.</summary>
    internal Size DrawnSize => FirstPaint ? Size.Empty : new Size(Backbuffer!.Width, Backbuffer.Height);

    /// <summary>
    /// Draws new frames, also while the view is hidden. A view that shows waits for its pictures as usual.
    /// The task never ends when the viewer ends first.
    /// </summary>
    /// <param name="count">Number of frames, at least 1.</param>
    /// <param name="size">Size of the frames in pixels while the view is hidden.</param>
    /// <param name="read">Function that returns the result, right after the last frame.</param>
    /// <param name="token">Token that ends the wait.</param>
    internal async Task<T> DrawFrames<T>(int count, Size size, Func<T> read, CancellationToken token)
    {
        if (Pictures.IsHidden)
        {
            // The time without frames doesn't count
            LastUpdate = Stopwatch.GetTimestamp();
        }

        var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var request = new FrameRequest(count, size, () => result.SetResult(read()));
        Request = request;

        try
        {
            return await result.Task.WaitAsync(token);
        }
        finally
        {
            // A cancelled call can end after the next one has started
            if (Request == request)
            {
                Request = null;
            }
        }
    }

    /// <summary>Draws new frames with all textures loaded, and reads the last one.</summary>
    /// <inheritdoc cref="DrawFrames"/>
    internal async Task<SKBitmap> CaptureFrame(int count, Size size, CancellationToken token)
    {
        var streaming = RendererContext.TextureStreaming;
        var streamingMode = streaming.Mode;
        streaming.Mode = TextureStreamingMode.Immediate;

        try
        {
            return await DrawFrames(count, size, () => Backbuffer!.ReadBitmap(), token);
        }
        finally
        {
            streaming.Mode = streamingMode;
        }
    }

    partial void AddRequestedFrame(ref Size size)
    {
        if (size.IsEmpty && Pictures.IsHidden && Request != null)
        {
            size = Request.Size;
        }
    }

    partial void OnFrameDrawn()
    {
        if (Request is not { } request)
        {
            return;
        }

        request.Remaining--;

        if (request.Remaining == 0)
        {
            Request = null;
            request.Finish();
        }
    }
}
#endif
