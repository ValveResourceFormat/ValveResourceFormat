#if DEBUG
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using SkiaSharp;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Shell;
using ValveResourceFormat.App.Viewers;

namespace ValveResourceFormat.App.Mcp;

/// <summary>Tool that records a video.</summary>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "The closing of the app ends the recording")]
internal sealed class VideoTools
{
    private readonly Application App;
    private readonly UiThread UiThread;
    private readonly ViewerFinder ViewerFinder;

    /// <summary>Video that waits for more frames, or null.</summary>
    private VideoRecording? Recording;

    private sealed record CameraKey(Vector3? Position = null, Vector3? Angles = null, Vector3? LookAt = null, float? Fov = null);

    public VideoTools(Application app, UiThread uiThread, ViewerFinder viewerFinder)
    {
        App = app;
        UiThread = uiThread;
        ViewerFinder = viewerFinder;
        app.Closing.Stopping.Register(() => Recording?.Dispose());
    }

    [Tool("Record a video of a 3D tab: for each frame, step the simulation by 'timestep' as step does, and capture the frame as screenshot does, or with 'window' the whole window. ffmpeg on the PATH encodes the frames as libx264 yuv420p, at 1/timestep frames per second. "
        + "'cameras' moves the camera before each frame, as the camera tool does. With 'finish' false the video stays open, so later calls add frames to it, such as one frame per call while other tools change the scene in between. Returns the frames written so far and the scene time.", Viewer = typeof(GLSceneViewer))]
    private async Task<object> RecordVideo(
        [Description("Tab id. Defaults to the active tab.")] int? tab,
        [Description("Absolute path of the .mp4 file. While a video is open, only calls with its path add to it.")] string path,
        [Description("Frames to step and capture in this call. Defaults to the number of 'cameras', or 1.")][Range(1, 36000)] int? frames = null,
        [Description("Seconds per frame, 1/60 for a 60 fps video. The first call of a video sets its frame rate.")][Range(0.002, 0.125)] float timestep = 1f / 60f,
        [Description("x264 constant rate factor of the first call of a video. Lower is better quality.")][Range(0, 51)] int crf = 16,
        [Description("False keeps the video open for more calls. True ends the file.")] bool finish = true,
        [Description("One camera per frame, each with any of 'position', 'angles', 'look_at' and 'fov' as the camera tool takes them.")] List<CameraKey>? cameras = null,
        [Description("Capture the whole window instead of the 3D view alone. The first call of a video sets it.")] bool window = false,
        [Description("Crop each frame to [x, y, width, height] in pixels from the top left. The first call of a video sets it.")] int[]? region = null,
        CancellationToken cancellationToken = default)
    {
        ImageTools.RequireAbsolute(path, nameof(path));

        if (Recording != null && !string.Equals(Recording.Path, path, StringComparison.OrdinalIgnoreCase))
        {
            throw new ToolException($"'{Recording.Path}' is still open. Finish it first.");
        }

        var count = frames ?? cameras?.Count ?? 1;

        if (cameras != null && cameras.Count != count)
        {
            throw new ArgumentException($"'cameras' has {cameras.Count} cameras for {count} frames.");
        }

        if (cameras?.Exists(static key => key.Angles != null && key.LookAt != null) == true)
        {
            throw new ArgumentException("Pass 'angles' or 'look_at' in a camera, not both.");
        }

        var (found, viewer) = await ViewerFinder.Find<GLSceneViewer>(tab, cancellationToken).ConfigureAwait(false);

        if (Recording?.ShowsWindow ?? window)
        {
            await ViewerFinder.RestoreWindow(cancellationToken).ConfigureAwait(false);
        }

        var size = await ViewerFinder.ShowPicture(found, viewer, cancellationToken).ConfigureAwait(false);
        var recording = Recording ??= new VideoRecording(path, timestep, crf, window, region);
        var drawCount = 0;

        try
        {
            // The UI has to draw the window after each frame
            var groupSize = recording.ShowsWindow ? 1 : ViewerFinder.LargestFrameGroup;

            for (var first = 0; first < count; first += groupSize)
            {
                // Draw each frame again without time, so that culling and exposure fit the new camera
                var draws = 2 * Math.Min(count - first, groupSize);

                if (recording.ShowsWindow)
                {
                    var frame = await ViewerFinder.RunFrames(found, viewer, token => viewer.LoadAllTextures(
                        () => viewer.KeepRunning(() => CaptureWindow(draws, token))), cancellationToken).ConfigureAwait(false);
                    recording.Add(frame);
                }
                else
                {
                    await ViewerFinder.RunFrames(found, viewer, token => viewer.LoadAllTextures(
                        () => Draw(draws, token)), cancellationToken).ConfigureAwait(false);
                }
            }

            if (finish)
            {
                Recording = null;
                await recording.Finish().ConfigureAwait(false);
            }
        }
        catch
        {
            App.Clock.Hold(true);
            Recording = null;
            recording.Dispose();
            throw;
        }

        var time = await ViewerFinder.Run(found, viewer, () => viewer.Renderer.Uptime, cancellationToken).ConfigureAwait(false);
        return new { Path = path, Frames = recording.FrameCount, Finished = finish, Time = time };

        Task<bool> Draw(int draws, CancellationToken token) => viewer.DrawFrames(draws, size, token, isFast: true, BeforeDraw, AfterDraw);

        async Task<SKBitmap> CaptureWindow(int draws, CancellationToken token)
        {
            await Draw(draws, token);
            return await App.OnUi(ReadWindow, token);
        }

        SKBitmap ReadWindow()
        {
            var frame = UiThread.ReadWindowPixels();

            // The user can select another tab or minimize the window during the recording
            if (viewer.Pictures.Shown == null || ViewerFinder.GetShownSize(viewer).IsEmpty)
            {
                frame.Dispose();
                throw new ToolException("The window stopped showing the tab, which ended the video. Record it again.");
            }

            return frame;
        }

        void BeforeDraw()
        {
            if (drawCount % 2 != 0)
            {
                return;
            }

            if (cameras != null)
            {
                var (position, angles, lookAt, fov) = cameras[drawCount / 2];
                ViewTools.MoveCamera(viewer, position, angles, lookAt, fov);
            }

            App.Clock.Step(viewer, timestep, timestep);
        }

        void AfterDraw()
        {
            drawCount++;

            if (drawCount % 2 == 0 && !recording.ShowsWindow)
            {
                recording.Add(viewer.ReadFrame());
            }
        }
    }
}
#endif
