#if DEBUG
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using SkiaSharp;

namespace ValveResourceFormat.App.Mcp;

/// <summary>Video that ffmpeg encodes from the frames of <c>record_video</c>.</summary>
/// <param name="path">Path of the file, whose extension decides the format.</param>
/// <param name="timestep">Duration of a frame in seconds.</param>
/// <param name="crf">Constant rate factor of x264, from 0 to 51.</param>
/// <param name="window">Value of <see cref="ShowsWindow"/>.</param>
/// <param name="region">Box [x, y, width, height] in pixels to crop each frame to, or null.</param>
internal sealed class VideoRecording(string path, float timestep, int crf, bool window, int[]? region) : IDisposable
{
    /// <summary>Longest wait for the error text of an ffmpeg that has ended.</summary>
    private static readonly TimeSpan ErrorTimeout = TimeSpan.FromSeconds(5);

    /// <summary>Frames that ffmpeg has not read yet. Drawing waits for ffmpeg when there are more.</summary>
    private readonly BlockingCollection<SKBitmap> Pending = new(boundedCapacity: 3);

    /// <summary>Process of ffmpeg, or null before the first frame.</summary>
    private Process? Ffmpeg;

    /// <summary>Task that returns everything that ffmpeg wrote to the error output.</summary>
    private Task<string> Errors = Task.FromResult(string.Empty);

    /// <summary>Task that ends when ffmpeg has read all frames or quit.</summary>
    private Task Writer = Task.CompletedTask;

    /// <summary>Size of all frames in pixels.</summary>
    private Size FrameSize;

    /// <summary>Whether <see cref="Dispose"/> was called. A viewer can still add the frame that it draws meanwhile.</summary>
    private volatile bool IsEnded;

    public string Path => path;

    /// <summary>Whether the frames show the whole window instead of the view.</summary>
    public bool ShowsWindow => window;

    /// <summary>Number of added frames.</summary>
    public int FrameCount { get; private set; }

    /// <summary>Queues a frame for ffmpeg and takes ownership of the bitmap. Blocks while the queue is full. Drops the frame after <see cref="Dispose"/>.</summary>
    /// <param name="frame">Pixels as BGRA.</param>
    /// <exception cref="ToolException">ffmpeg did not start or has quit, or the frame has another size than the first one.</exception>
    public void Add(SKBitmap frame)
    {
        if (IsEnded)
        {
            frame.Dispose();
            return;
        }

        var size = new Size(frame.Width, frame.Height);

        if (Ffmpeg == null)
        {
            Ffmpeg = Start(size);
            FrameSize = size;
        }

        if (size != FrameSize)
        {
            throw new ToolException($"The frame size changed from {FrameSize.Width}x{FrameSize.Height} to {size.Width}x{size.Height}. set_viewport can hold it.");
        }

        try
        {
            Pending.Add(frame);
        }
        catch (InvalidOperationException) when (IsEnded)
        {
            frame.Dispose();
            return;
        }
        catch (InvalidOperationException)
        {
            var error = Errors.Wait(ErrorTimeout) ? Errors.Result : string.Empty;
            throw new ToolException($"ffmpeg stopped reading frames: {error}");
        }

        FrameCount++;
    }

    /// <summary>Ends the video, and waits until the file is complete.</summary>
    /// <exception cref="ToolException">ffmpeg failed.</exception>
    public async Task Finish()
    {
        Dispose();

        if (Ffmpeg == null)
        {
            return;
        }

        await Writer.ConfigureAwait(false);
        await Ffmpeg.WaitForExitAsync().ConfigureAwait(false);

        if (Ffmpeg.ExitCode != 0)
        {
            throw new ToolException($"ffmpeg failed: {await Errors.ConfigureAwait(false)}");
        }

        Ffmpeg.Dispose();
    }

    /// <summary>Ends the video after the frames already added, without waiting for ffmpeg.</summary>
    public void Dispose()
    {
        IsEnded = true;
        Pending.CompleteAdding();
    }

    private Process Start(Size size)
    {
        var start = new ProcessStartInfo("ffmpeg")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardError = true,
        };

        foreach (var argument in GetArguments(size))
        {
            start.ArgumentList.Add(argument);
        }

        Process process;

        try
        {
            process = Process.Start(start)!;
        }
        catch (Win32Exception e)
        {
            throw new ToolException($"Could not start ffmpeg, which must be on the PATH: {e.Message}");
        }

        Errors = process.StandardError.ReadToEndAsync();
        Writer = Task.Factory.StartNew(() => Write(process.StandardInput.BaseStream), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        return process;
    }

    /// <summary>Gets the command line of ffmpeg for frames of a size in pixels.</summary>
    private string[] GetArguments(Size size)
    {
        var framesPerSecond = 1d / timestep;
        var crop = string.Empty;

        if (region != null)
        {
            var bounds = ImageTools.RegionBounds(region, size.Width, size.Height, nameof(region));
            crop = string.Create(CultureInfo.InvariantCulture, $"crop={bounds.Width}:{bounds.Height}:{bounds.Left}:{bounds.Top},");
        }

        return
        [
            "-y", "-loglevel", "error",
            "-f", "rawvideo", "-pix_fmt", "bgra", "-s", $"{size.Width}x{size.Height}", "-framerate", framesPerSecond.ToString("0.######", CultureInfo.InvariantCulture), "-i", "-",

            // The pixel format of the output needs an even size
            "-vf", $"{crop}crop=trunc(iw/2)*2:trunc(ih/2)*2",

            // A key frame about every second
            "-c:v", "libx264", "-crf", crf.ToString(CultureInfo.InvariantCulture), "-preset", "veryfast", "-g", Math.Round(framesPerSecond).ToString(CultureInfo.InvariantCulture), "-pix_fmt", "yuv420p",
            "-movflags", "+faststart", path,
        ];
    }

    private void Write(Stream input)
    {
        try
        {
            foreach (var frame in Pending.GetConsumingEnumerable())
            {
                using (frame)
                {
                    input.Write(frame.GetPixelSpan());
                }
            }

            input.Close();
        }
        catch (IOException)
        {
            // ffmpeg has quit, so the next frame fails with the error of ffmpeg
            Pending.CompleteAdding();
        }
    }
}
#endif
