#if DEBUG
using System.Drawing;
using System.Threading;
using System.Threading.Tasks;
using SkiaSharp;
using ValveResourceFormat.Renderer.Materials;

namespace ValveResourceFormat.App.Drawing;

/// <summary>Frames and time for the tools of the automation server. Viewer thread only, unless a member says otherwise.</summary>
partial class GLBaseControl
{
    /// <param name="count">Number of frames to draw.</param>
    /// <param name="size">Size of the frames in pixels that fill no picture.</param>
    private sealed class FrameRequest(int count, Size size)
    {
        public int Remaining = count;
        public readonly Size Size = size;

        /// <summary>Whether only the last frame fills a picture.</summary>
        public bool IsFast { get; init; }

        /// <summary>Callback before each frame, or null.</summary>
        public Action? BeforeFrame { get; init; }

        /// <summary>Callback after each frame, or null.</summary>
        public Action? AfterFrame { get; init; }

        /// <summary>Callback right after the last frame.</summary>
        public required Action Finish { get; init; }

        /// <summary>Callback for an error of the other callbacks, which ends the request.</summary>
        public required Action<Exception> Fail { get; init; }
    }

    /// <summary>Frames that the running tool waits for, or null.</summary>
    private FrameRequest? Request;

    /// <summary>Whether no frame is paused, also without a <see cref="Request"/>.</summary>
    private bool IsKeptRunning;

    /// <summary>Clock of the app. Set before <see cref="GLThread.Start"/>.</summary>
    internal AutomationClock Clock { get; set; } = new();

    /// <summary>Number of the last change of a control, or 0 before the first one. UI thread only.</summary>
    internal long LastChange => Values.SentNumber;

    /// <summary>Whether the values of the UI contain a change. UI thread only.</summary>
    /// <param name="number">Number from <see cref="LastChange"/>.</param>
    internal bool HasApplied(long number) => Values.IsApplied(number);

    /// <summary>
    /// Draws new frames that aren't paused, also while the view is hidden. An error of a callback ends the task, and the viewer goes on.
    /// The task never ends when the viewer ends first.
    /// </summary>
    /// <param name="count">Number of frames, at least 1.</param>
    /// <param name="size">Size in pixels of frames that fill no picture, such as those of a hidden view.</param>
    /// <param name="read">Function that returns the result, right after the last frame.</param>
    /// <param name="token">Token that ends the wait.</param>
    /// <param name="isFast">Whether only the last frame fills a picture of a view that shows. The others don't wait for the UI.</param>
    /// <param name="beforeFrame">Callback before each frame, which can move the camera.</param>
    /// <param name="afterFrame">Callback after each frame, which can read the frame.</param>
    internal async Task<T> DrawFrames<T>(int count, Size size, Func<T> read, CancellationToken token, bool isFast = false, Action? beforeFrame = null, Action? afterFrame = null)
    {
        var result = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var request = new FrameRequest(count, size)
        {
            IsFast = isFast,
            BeforeFrame = beforeFrame,
            AfterFrame = afterFrame,
            Finish = () => result.SetResult(read()),
            Fail = result.SetException,
        };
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

    /// <summary>Draws new frames without reading a result.</summary>
    /// <inheritdoc cref="DrawFrames{T}"/>
    internal Task<bool> DrawFrames(int count, Size size, CancellationToken token, bool isFast = false, Action? beforeFrame = null, Action? afterFrame = null)
        => DrawFrames(count, size, static () => true, token, isFast, beforeFrame, afterFrame);

    /// <summary>Runs work that draws frames and reads the window, without a paused frame in between.</summary>
    internal async Task<T> KeepRunning<T>(Func<Task<T>> work)
    {
        IsKeptRunning = true;

        try
        {
            return await work();
        }
        finally
        {
            IsKeptRunning = false;
        }
    }

    /// <summary>Runs work that draws frames, each with all textures loaded.</summary>
    internal async Task<T> LoadAllTextures<T>(Func<Task<T>> work)
    {
        var streaming = RendererContext.TextureStreaming;
        var streamingMode = streaming.Mode;
        streaming.Mode = TextureStreamingMode.Immediate;

        try
        {
            return await work();
        }
        finally
        {
            streaming.Mode = streamingMode;
        }
    }

    /// <summary>Draws new frames with all textures loaded, and reads the last one.</summary>
    /// <param name="count">Number of frames, at least 1.</param>
    /// <param name="size">Size in pixels of frames that fill no picture, such as those of a hidden view.</param>
    /// <param name="isCopy">Whether to read the picture for the clipboard instead, such as an object without the background.</param>
    /// <param name="token">Token that ends the wait.</param>
    internal Task<SKBitmap> CaptureFrame(int count, Size size, bool isCopy, CancellationToken token)
    {
        Func<SKBitmap> read = isCopy ? ReadPictureToCopy : ReadFrame;
        return LoadAllTextures(() => DrawFrames(count, size, read, token));
    }

    partial void AddRequestedFrame(ref bool isRunning, ref Size size)
    {
        isRunning |= IsKeptRunning;

        if (Request == null)
        {
            return;
        }

        isRunning = true;
        IsOutdated = true;

        if (Pictures.IsHidden || (Request.IsFast && Request.Remaining > 1))
        {
            size = Request.Size;
        }
    }

    partial void OnFrameStarting()
    {
        if (Request is { BeforeFrame: { } beforeFrame } request)
        {
            RunCallback(request, beforeFrame);
        }
    }

    partial void HoldTime(ref float frameTime) => frameTime = Clock.Advance(this, frameTime);

    partial void OnFrameDrawn()
    {
        if (Request is not { } request)
        {
            return;
        }

        if (request.AfterFrame is { } afterFrame)
        {
            RunCallback(request, afterFrame);
        }

        request.Remaining--;

        if (request.Remaining == 0 && Request == request)
        {
            Request = null;
            RunCallback(request, request.Finish);
        }
    }

    private void RunCallback(FrameRequest request, Action callback)
    {
        try
        {
            callback();
        }
        catch (Exception e)
        {
            Request = null;
            request.Fail(e);
        }
    }
}
#endif
