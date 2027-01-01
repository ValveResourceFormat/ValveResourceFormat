#if DEBUG
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Drawing;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Viewers;
using ValveResourceFormat.Renderer;

namespace ValveResourceFormat.App.Mcp;

/// <summary>Tool that measures how fast a viewer draws.</summary>
internal sealed class StatsTools(ViewerFinder viewerFinder)
{
    /// <summary>Number of frames to draw first. They create the GPU queries, whose readings arrive some frames later.</summary>
    private const int WarmUpFrames = 4;

    [Tool("Render new frames of a 3D tab and return its performance numbers. 'exposure' is auto while the scene sets it, or manual with the Exposure slider, and its value is the linear scalar applied before tonemapping. 'counters' are the last frame's, without zeros. 'frame' is the spread of the per-frame CPU, GPU, swap wait and swap to swap period. 'timings' are the CPU and GPU milliseconds of each render pass, averaged over the frames with their standard deviation and maximum, in frame order with 'depth' for nesting. GPU readings arrive a few frames late, so 'gpu_samples' counts them and a row may have none.", Viewer = typeof(GLSceneViewer))]
    private async Task<object> GetRenderStats(
        [Description("Tab id. Defaults to the active tab.")] int? tab = null,
        [Description("Frames to average the timings over.")][Range(1, 600)] int frames = 1,
        CancellationToken cancellationToken = default)
    {
        var (found, viewer) = await viewerFinder.Find<GLSceneViewer>(tab, cancellationToken).ConfigureAwait(false);
        var size = await viewerFinder.ShowPicture(found, viewer, cancellationToken).ConfigureAwait(false);

        return await viewerFinder.RunFrames(found, viewer, token => Measure(viewer, frames, size, token), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Draws frames and describes their numbers. Viewer thread only.</summary>
    private static async Task<object> Measure(GLSceneViewer viewer, int frames, Size size, CancellationToken cancellationToken)
    {
        var stats = viewer.Renderer.PerfStats;
        var timings = stats.Timings;
        List<Timings.TimingAverage> averages;

        try
        {
            viewer.PerformanceTexts.CapturesForTool = true;
            await viewer.DrawFrames(WarmUpFrames, size, cancellationToken);

            timings.StartAveraging();
            await viewer.DrawFrames(frames, size, cancellationToken);
        }
        finally
        {
            averages = timings.StopAveraging();
            viewer.PerformanceTexts.CapturesForTool = false;
        }

        var (cpu, gpu, swap, period) = timings.LastFrameDistributions;

        return new
        {
            Exposure = DescribeExposure(viewer),
            Counters = stats.Snapshot()
                .Where(static counter => counter.Value != 0 && double.IsFinite(counter.Value))
                .ToDictionary(static counter => JsonNamingPolicy.SnakeCaseLower.ConvertName(counter.Key), static counter => Math.Round(counter.Value, 3)),
            Frames = timings.AveragedFrames,
            Frame = new
            {
                CpuMs = DescribeDistribution(cpu),
                GpuMs = DescribeDistribution(gpu),
                SwapMs = DescribeDistribution(swap),
                PeriodMs = DescribeDistribution(period),
            },
            Timings = averages.Select(average => DescribeTiming(average, timings.AveragedFrames)).ToList(),
        };
    }

    /// <summary>Describes the exposure of the last frame, or the fixed one of the user. Viewer thread only.</summary>
    public static object DescribeExposure(GLSceneViewer viewer)
    {
        var postprocess = viewer.Renderer.Postprocess;
        var isManual = postprocess.CustomExposure != -1;
        var value = isManual ? postprocess.CustomExposure : postprocess.TonemapScalar;

        return new
        {
            Mode = isManual ? "manual" : "auto",
            Value = Math.Round(value, 4),
        };
    }

    private static object? DescribeDistribution(Timings.FrameDistribution? distribution)
    {
        if (distribution is not { } times)
        {
            return null;
        }

        return new
        {
            Mean = Math.Round(times.Mean, 3),
            P50 = Math.Round(times.P50, 3),
            P95 = Math.Round(times.P95, 3),
            P99 = Math.Round(times.P99, 3),
            Max = Math.Round(times.Max, 3),
            StdDev = Math.Round(times.StdDev, 3),
            times.Samples,
        };
    }

    /// <param name="average">Average of a render pass.</param>
    /// <param name="frameCount">Number of measured frames.</param>
    private static object DescribeTiming(Timings.TimingAverage average, int frameCount) => new
    {
        average.Name,
        Depth = McpJson.Positive(average.Depth),
        CpuMs = Math.Round(average.CpuMs, 3),
        CpuSd = Math.Round(average.CpuStdDev, 3),
        CpuMax = Math.Round(average.CpuMax, 3),
        GpuMs = Round(average.GpuMs),
        GpuSd = Round(average.GpuStdDev),
        GpuMax = Round(average.GpuMax),
        GpuSamples = McpJson.Positive(average.GpuSamples),
        CpuSamples = average.CpuSamples != frameCount ? average.CpuSamples : (int?)null,
    };

    private static double? Round(double? milliseconds) => milliseconds is { } value ? Math.Round(value, 3) : null;
}
#endif
