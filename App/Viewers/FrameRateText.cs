using System.Diagnostics;
using OpenTK.Graphics.OpenGL;
using ValveResourceFormat.Renderer;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Text with the frame rate of a viewer and the durations of a frame on processor and graphics card. Viewer thread only.</summary>
internal sealed class FrameRateText
{
    /// <summary>Time for which the numbers stay the same.</summary>
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(0.1);

    private readonly TextRenderer.TextBuffer Text = new("FPS: 10000  CPU: 10000.0ms  GPU: 10000.0ms");

    /// <summary>Durations of the last frames in seconds, of which the first <see cref="FrameCount"/> are valid.</summary>
    private readonly float[] FrameTimes = new float[30];
    private int FrameCount;

    /// <summary>Index of the oldest entry in <see cref="FrameTimes"/>, which is replaced next.</summary>
    private int NextFrame;

    /// <summary>Timestamp of the last change of <see cref="Text"/>.</summary>
    private long LastChange;

    /// <summary>Timestamp of the start of the current frame.</summary>
    private long FrameStart;

    /// <summary>Query that measures the current frame.</summary>
    private int CurrentQuery;

    /// <summary>Query of an earlier frame, whose result has arrived by the next change of <see cref="Text"/>.</summary>
    private int FinishedQuery;

    public void Load()
    {
        CurrentQuery = GraphicsDevice.CreateQuery(QueryTarget.TimeElapsed, "Frame Time Query");
        FinishedQuery = GraphicsDevice.CreateQuery(QueryTarget.TimeElapsed, "Frame Time Query");

        // Needed to fix crash on certain drivers
        GL.BeginQuery(QueryTarget.TimeElapsed, FinishedQuery);
        GL.EndQuery(QueryTarget.TimeElapsed);
    }

    /// <summary>Starts to measure the times of processor and graphics card.</summary>
    public void BeginFrame()
    {
        FrameStart = Stopwatch.GetTimestamp();
        GL.BeginQuery(QueryTarget.TimeElapsed, CurrentQuery);
    }

    public static void EndFrame() => GL.EndQuery(QueryTarget.TimeElapsed);

    /// <summary>Counts a frame for the average.</summary>
    /// <param name="frameTime">Time since the last frame in seconds, or 0 for a frame after a pause, which doesn't count.</param>
    public void Count(float frameTime)
    {
        if (frameTime > 0f)
        {
            FrameTimes[NextFrame] = frameTime;
            NextFrame = (NextFrame + 1) % FrameTimes.Length;
            FrameCount = Math.Min(FrameCount + 1, FrameTimes.Length);
        }
    }

    /// <summary>Gets the text with the average of the last frames.</summary>
    public TextRenderer.TextMemory Update()
    {
        var now = Stopwatch.GetTimestamp();

        if (FrameCount > 0 && Stopwatch.GetElapsedTime(LastChange, now) >= Interval)
        {
            LastChange = now;
            Format(Stopwatch.GetElapsedTime(FrameStart, now));
        }

        return Text;
    }

    private void Format(TimeSpan cpuTime)
    {
        (CurrentQuery, FinishedQuery) = (FinishedQuery, CurrentQuery);
        GL.GetQueryObject(CurrentQuery, GetQueryObjectParam.QueryResultNoWait, out long gpuNanoseconds);

        var sum = 0f;

        foreach (var frameTime in FrameTimes.AsSpan(0, FrameCount))
        {
            sum += frameTime;
        }

        Text.Format($"FPS: {FrameCount / sum,-3:0}  CPU: {cpuTime.TotalMilliseconds,-4:0.0}ms  GPU: {gpuNanoseconds / 1_000_000f,-4:0.0}ms");
    }
}
