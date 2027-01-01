#if DEBUG
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Viewers;

namespace ValveResourceFormat.App.Mcp;

/// <summary>Tools that hold and advance the time of the scenes.</summary>
internal sealed class TimeTools(Application app, ViewerFinder viewerFinder)
{
    [Tool("Freeze time in every tab: entities, particles, animation and shader time. Frames still render, so the camera can move and screenshots repeat. Particles do not emit while paused, so use step to run them.", Concurrent = true)]
    private object Pause([Description("False returns to real time and ends a running step.")] bool paused = true)
    {
        app.Clock.Hold(paused);
        return new { Paused = paused };
    }

    [Tool("Pause, advance a 3D tab by exactly 'seconds' in fixed frames, and stay paused. Returns the scene time in seconds, which is short of the full step when pause ended it. A tab reloaded while paused restarts at time zero, so two runs with the same steps match. "
        + "A particle system restarted in place plays differently each time, unless set_particles pins its seed.", Viewer = typeof(GLSceneViewer))]
    private async Task<object> Step(
        [Description("Tab id. Defaults to the active tab.")] int? tab,
        [Description("Seconds to simulate.")][Range(0d, 600d, MinimumIsExclusive = true)] float seconds,
        [Description("Seconds per frame. Defaults to one entity tick, 1/64.")][Range(0.002, 0.125)] float timestep = 1f / 64f,
        CancellationToken cancellationToken = default)
    {
        var (found, viewer) = await viewerFinder.Find<GLSceneViewer>(tab, cancellationToken).ConfigureAwait(false);
        var size = await viewerFinder.ShowPicture(found, viewer, cancellationToken).ConfigureAwait(false);

        try
        {
            app.Clock.Step(viewer, seconds, timestep);

            var remaining = app.Clock.RemainingFrames;

            while (remaining > 0)
            {
                var count = Math.Min(remaining, ViewerFinder.LargestFrameGroup);
                await viewerFinder.RunFrames(found, viewer, token => viewer.DrawFrames(count, size, token, isFast: true), cancellationToken).ConfigureAwait(false);
                remaining = app.Clock.RemainingFrames;
            }
        }
        catch
        {
            app.Clock.Hold(true);
            throw;
        }

        var time = await viewerFinder.Run(found, viewer, () => viewer.Renderer.Uptime, cancellationToken).ConfigureAwait(false);
        return new { Time = time };
    }

    [Tool("Read or set the world simulation of a map tab, as its Play, Pause and Stop buttons do. "
        + "Playing from stopped spawns the map's entities again at round start, and runs their logic. The camera keeps flying until walk mode is turned on. Stopping puts the world back as it loaded and leaves walk mode. Entities keep their ids. "
        + "A playing world advances only while time runs. So while the pause tool holds time, step to run logic such as logic_auto outputs and point_template spawns.", Viewer = typeof(GLWorldViewer))]
    private async Task<object> Simulation(
        [Description("Tab id. Defaults to the active tab.")] int? tab = null,
        [Description("State to set. Paused from stopped plays first, so the world spawns and holds. Omit to read the state.")] SimulationState? state = null,
        CancellationToken cancellationToken = default)
    {
        var (found, viewer) = await viewerFinder.Find<GLWorldViewer>(tab, cancellationToken).ConfigureAwait(false);

        // The tab gets selected also when nothing changes
        var size = await viewerFinder.Show(found, viewer, cancellationToken).ConfigureAwait(false);
        var simulation = viewer.Simulation;
        var current = simulation == null ? SimulationState.Stopped : await app.OnUi(() => simulation.State, cancellationToken).ConfigureAwait(false);

        if (state is not { } requested || requested == current)
        {
            return new { State = current };
        }

        if (simulation == null)
        {
            throw new ToolException("The world stayed stopped. Only a map has entities to simulate.");
        }

        if (current == SimulationState.Stopped && requested == SimulationState.Paused)
        {
            await Set(SimulationState.Playing).ConfigureAwait(false);
        }

        await Set(requested).ConfigureAwait(false);
        return new { State = requested };

        async Task Set(SimulationState next)
        {
            await app.OnUi(() =>
            {
                simulation.Set(next);
                return true;
            }, cancellationToken).ConfigureAwait(false);

            if (next == SimulationState.Stopped)
            {
                // Ends the glide out of walk mode, which would stand still while the time is held
                await viewerFinder.Run(found, viewer, () =>
                {
                    viewer.Input.SaveCameraForTransition(transitionDuration: 0f);
                    return true;
                }, cancellationToken).ConfigureAwait(false);
            }

            if (!size.IsEmpty)
            {
                await viewerFinder.RunFrames(found, viewer, token => viewer.DrawFrames(1, size, token), cancellationToken).ConfigureAwait(false);
            }
        }
    }
}
#endif
