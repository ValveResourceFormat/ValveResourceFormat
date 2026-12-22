#if DEBUG
using System.Collections.Concurrent;
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using GUI.Types.GLViewers;
using GUI.Utils;
using OpenTK.Graphics.OpenGL;
using OpenTK.Windowing.GraphicsLibraryFramework;
using ValveResourceFormat.IO;
using ValveResourceFormat.Particles;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.Renderer.Materials;
using ValveResourceFormat.Renderer.SceneNodes;
using ValveResourceFormat.ResourceTypes;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Dwm;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.Storage.Xps;

namespace GUI.Automation;

/// <summary>Tools that control simulation time and inspect, place and drive particle systems.</summary>
internal sealed partial class McpTools
{
    private const string ControlPointsDescription = "Control point positions by index, 0 to 63, such as {\"1\": [0, 0, 100]}. Orientations stay.";
    private const int MaxControlPoint = 63;

    // Stepped frames are requested in small batches, so a pause that ends the step stops them soon
    private const int StepBatchFrames = 64;

    private VideoRecording? Recording;

    private sealed record CameraKey(Vector3? Position = null, Vector3? Angles = null, Vector3? LookAt = null, float? Fov = null);

    /// <summary>The particle systems that spawn_particle added, the only ones set_particles removes. Only the keys are used.</summary>
    private readonly ConditionalWeakTable<ParticleSceneNode, object?> SpawnedParticles = [];

    [Tool("Freeze time in every tab: entities, particles, animation and shader time. Frames still render, so the camera can move and screenshots repeat. Particles do not emit while paused, so use step to run them.", Concurrent = true, Redraws = true)]
    private static object Pause([Description("False returns to real time and ends a running step.")] bool paused = true)
    {
        AutomationClock.SetPaused(paused);
        return new { Paused = paused };
    }

    [Tool("Pause, advance a 3D tab by exactly 'seconds' in fixed frames, and stay paused. Returns the scene time in seconds, which is short of the full step when pause ended it. A tab reloaded while paused restarts at time zero, so two runs with the same steps match. "
        + "A particle system restarted in place plays differently each time, unless set_particles pins its seed.")]
    private static async Task<object> Step(
        GLSceneViewer viewer,
        [Description("Seconds to simulate.")][Range(0d, 600d, MinimumIsExclusive = true)] float seconds,
        [Description("Seconds per frame. Defaults to one entity tick, 1/64.")][Range(0.002, 0.125)] float timestep = 1f / 64f,
        CancellationToken cancellationToken = default)
    {
        await ShowForFrames(viewer, readsPixels: false, cancellationToken).ConfigureAwait(false);
        var crash = ReportedErrors.NextAsync();

        // Each stepped frame would otherwise wait for the display, though only the last one is seen
        await WithGl(viewer, () => GLFW.SwapInterval(0), cancellationToken).ConfigureAwait(false);

        try
        {
            AutomationClock.Step(seconds, timestep);

            while (AutomationClock.IsStepping)
            {
                var frames = Math.Min(AutomationClock.StepFramesLeft, StepBatchFrames);
                await DrawShownFrames(viewer, frames, crash, cancellationToken).ConfigureAwait(false);
            }

            // The last stepped frame simulated and drew, and one more frame makes sure the window shows it
            await DrawShownFrames(viewer, 1, crash, cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            AutomationClock.SetPaused(true);
            throw;
        }
        finally
        {
            await RestoreWithGl(viewer, () => GLFW.SwapInterval(Settings.Config.Vsync)).ConfigureAwait(false);
        }

        return new { Time = viewer.Renderer.Uptime };
    }

    [Tool("Record a video of a 3D tab: for each frame, step the simulation by 'timestep' as step does, and capture the frame as screenshot does, or with 'window' the whole window. ffmpeg on the PATH encodes the frames as libx264 yuv420p, at 1/timestep frames per second. "
        + "'cameras' moves the camera before each frame, as the camera tool does. With 'finish' false the video stays open, so later calls add frames to it, such as one frame per call while other tools change the scene in between. Returns the frames written so far and the scene time.")]
    private async Task<object> RecordVideo(
        GLSceneViewer viewer,
        [Description("Absolute path of the .mp4 file. While a video is open, only calls with its path add to it.")] string path,
        [Description("Frames to step and capture in this call. Defaults to the number of 'cameras', or 1.")][Range(1, 36000)] int? frames = null,
        [Description("Seconds per frame, 1/60 for a 60 fps video. The first call of a video sets its frame rate.")][Range(0.002, 0.125)] float timestep = 1f / 60f,
        [Description("x264 constant rate factor of the first call of a video. Lower is better quality.")][Range(0, 51)] int crf = 16,
        [Description("False keeps the video open for more calls. True ends the file.")] bool finish = true,
        [Description("One camera per frame, each with any of 'position', 'angles', 'look_at' and 'fov' as the camera tool takes them.")] List<CameraKey>? cameras = null,
        [Description("Capture the visible window frame as PrintWindow shows it, with the 3D view's frame in place of its stale pixels, instead of the 3D view alone. The first call of a video sets it. Each frame then waits on the UI thread.")] bool window = false,
        [Description("Crop each frame to [x, y, width, height] in pixels from the top left. The first call of a video sets it.")] int[]? region = null,
        CancellationToken cancellationToken = default)
    {
        RequireAbsolute(path, nameof(path));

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

        await ShowForFrames(viewer, readsPixels: true, cancellationToken).ConfigureAwait(false);
        var crash = ReportedErrors.NextAsync();
        var recording = Recording ??= new VideoRecording(path, timestep, crf, window, region);

        var streaming = viewer.RendererContext.TextureStreaming;
        var streamingMode = streaming.Mode;
        streaming.Mode = TextureStreamingMode.Immediate;
        await WithGl(viewer, () => GLFW.SwapInterval(0), cancellationToken).ConfigureAwait(false);
        var frame = 0;
        var stepped = false;

        try
        {
            // A window frame is captured on the UI thread between two frames
            var batch = recording.Window ? 1 : StepBatchFrames;

            for (var drawn = 0; drawn < count; drawn += batch)
            {
                // Each frame draws a second time without advancing, so occlusion culling and auto exposure use its own camera
                await DrawShownFrames(viewer, 2 * Math.Min(count - drawn, batch), crash, cancellationToken, BeforeFrame, AfterFrame).ConfigureAwait(false);

                if (recording.Window)
                {
                    await OnUi(() => recording.AddWindow(viewer), cancellationToken).ConfigureAwait(false);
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
            AutomationClock.SetPaused(true);
            Recording = null;
            recording.Dispose();
            throw;
        }
        finally
        {
            streaming.Mode = streamingMode;
            await RestoreWithGl(viewer, () =>
            {
                GLFW.SwapInterval(Settings.Config.Vsync);
                recording.DeletePixelBuffers();
            }).ConfigureAwait(false);
        }

        return new { Path = path, recording.Frames, Finished = finish, Time = viewer.Renderer.Uptime };

        void BeforeFrame()
        {
            if (stepped)
            {
                return;
            }

            if (cameras?[frame] is { } key)
            {
                MoveCamera(viewer, key.Position, key.Angles, key.LookAt, key.Fov);
            }

            AutomationClock.Step(timestep, timestep);
        }

        void AfterFrame()
        {
            stepped = !stepped;

            if (stepped)
            {
                return;
            }

            if (recording.Window)
            {
                recording.ReadView(viewer);
            }
            else
            {
                recording.Add(viewer, last: frame == count - 1);
            }

            frame++;
        }
    }

    [Tool("Read or set the world simulation of a map tab, as its Play, Pause and Stop buttons do. "
        + "Playing from stopped spawns the map's entities again at round start, and runs their logic. The camera keeps flying until walk mode is turned on. Stopping puts the world back as it loaded and leaves walk mode. Entities keep their ids. "
        + "A playing world advances only while time runs. So while the pause tool holds time, step to run logic such as logic_auto outputs and point_template spawns.", Redraws = true)]
    private static async Task<object> Simulation(
        GLWorldViewer viewer,
        [Description("State to set. Paused from stopped plays first, so the world spawns and holds. Omit to read the state.")] GLWorldViewer.SimulationState? state = null,
        CancellationToken cancellationToken = default)
    {
        if (state == null || state == viewer.Simulation)
        {
            return new UnchangedReply(new { State = viewer.Simulation });
        }

        await ShowForFrames(viewer, readsPixels: false, cancellationToken).ConfigureAwait(false);
        var crash = ReportedErrors.NextAsync();

        if (state == GLWorldViewer.SimulationState.Paused && viewer.Simulation == GLWorldViewer.SimulationState.Stopped)
        {
            viewer.QueueSimulation(GLWorldViewer.SimulationRequest.Play);
            await DrawShownFrames(viewer, 1, crash, cancellationToken).ConfigureAwait(false);
        }

        var request = state switch
        {
            GLWorldViewer.SimulationState.Playing => GLWorldViewer.SimulationRequest.Play,
            GLWorldViewer.SimulationState.Paused => GLWorldViewer.SimulationRequest.Pause,
            _ => GLWorldViewer.SimulationRequest.Stop,
        };

        // The render thread owns the entity world, so the next frame applies the change
        viewer.QueueSimulation(request);
        await DrawShownFrames(viewer, 1, crash, cancellationToken).ConfigureAwait(false);

        // Stopping leaves walk mode with a fly-out, which would run on scene time
        if (state == GLWorldViewer.SimulationState.Stopped)
        {
            await WithGl(viewer, () => viewer.Input.SaveCameraForTransition(transitionDuration: 0f), cancellationToken).ConfigureAwait(false);
        }

        // World geometry opened without its map has no entities to run
        if (viewer.Simulation != state)
        {
            throw new ToolException($"The world stayed {viewer.Simulation.ToString().ToLowerInvariant()}. Only a map has entities to simulate.");
        }

        return new { State = viewer.Simulation };
    }

    [Tool("List the particle systems of a 3D tab. 'age' is in seconds, 'particles' counts the live particles of the system and its children, and 'skipped_renderers' are renderer classes that are not implemented and draw nothing.")]
    private object GetParticles(
        GLSceneViewer viewer,
        [Description("Only systems that this entity plays.")] int? entity = null,
        [Description("Only systems within 'radius' of this world point, nearest first.")] Vector3? near = null,
        [Description("Distance from 'near', in world units.")][Range(0, double.MaxValue)] float radius = 512f,
        [Description("Maximum systems to return.")][Range(1, int.MaxValue)] int limit = 20,
        [Description("Add the tree of child systems, each with its own particle count and the average color, alpha, radius and position of its particles.")] bool tree = false)
    {
        var entities = MapEntities(viewer);
        var data = EntityData(entities, entity);
        var systems = AllNodes(viewer).OfType<ParticleSceneNode>()
            .Where(node => data == null || ReferenceEquals(node.EntityData, data))
            .Select(node => (Node: node, Position: Vector3.Transform(node.Transform.Translation, node.Scene.ToViewerWorld)))
            .Where(system => near == null || Vector3.Distance(system.Position, near.Value) <= radius)
            .OrderBy(system => near == null ? 0f : Vector3.Distance(system.Position, near.Value))
            .ToList();

        return new
        {
            Systems = systems.Take(limit).Select(system => DescribeParticleSystem(entities, system.Node, system.Position, tree)).ToList(),
            Total = systems.Count,
        };
    }

    private object DescribeParticleSystem(EntityTable? entities, ParticleSceneNode node, Vector3 position, bool tree)
    {
        var simulation = node.ParticleSimulation;

        return new
        {
            Name = node.Name ?? simulation.Name,
            Node = NodeIds.IdOf(node),
            Entity = EntityId(entities, node.EntityData),
            Hidden = HiddenReason(node),
            Paused = Flag(node.IsPaused),
            Finished = Flag(node.IsFinished),
            simulation.RenderState.Age,
            Particles = NonZero(CountParticles(simulation)),
            Position = position,
            ControlPoints = UsedControlPoints(simulation.RenderState),
            SkippedRenderers = node.SkippedRendererClasses.Distinct().ToList(),
            Tree = tree ? DescribeParticleTree(simulation, node.Scene.ToViewerWorld) : null,
        };
    }

    /// <summary>
    /// The positions of the control points of a system, by index. Points below the highest used one
    /// start at zero whether or not something sets them, so the result omits points still at zero.
    /// </summary>
    private static Dictionary<int, Vector3> UsedControlPoints(ParticleSystemState state)
    {
        var points = new Dictionary<int, Vector3>
        {
            [0] = state.GetControlPoint(0).Position,
        };

        for (var i = 1; i <= state.HighestControlPoint; i++)
        {
            var position = state.GetControlPoint(i).Position;

            if (position != Vector3.Zero)
            {
                points[i] = position;
            }
        }

        return points;
    }

    private static int CountParticles(ParticleSystemSimulation simulation) => simulation.Particles.Count + simulation.Children.Sum(CountParticles);

    private static object DescribeParticleTree(ParticleSystemSimulation simulation, Matrix4x4 toViewerWorld)
    {
        var particles = simulation.Particles.Current;

        return new
        {
            simulation.Name,
            Particles = NonZero(particles.Length),
            simulation.RenderState.Age,
            Finished = Flag(simulation.IsFinished()),
            Average = particles.IsEmpty ? null : AverageParticle(particles, toViewerWorld),
            Children = simulation.Children.Select(child => DescribeParticleTree(child, toViewerWorld)).ToList(),
        };
    }

    private static object AverageParticle(ParticleSpan particles, Matrix4x4 toViewerWorld)
    {
        var color = Vector3.Zero;
        var alpha = 0f;
        var radius = 0f;
        var position = Vector3.Zero;

        for (var i = 0; i < particles.Length; i++)
        {
            color += particles.ReadVector(ParticleField.Color, i);
            alpha += particles.ReadFloat(ParticleField.Alpha, i);
            radius += particles.ReadFloat(ParticleField.Radius, i);
            position += particles.ReadVector(ParticleField.Position, i);
        }

        var count = particles.Length;

        return new
        {
            Color = color / count,
            Alpha = alpha / count,
            Radius = radius / count,
            Position = Vector3.Transform(position / count, toViewerWorld),
        };
    }

    [Tool("Add a particle system to a 3D tab, loaded from the tab's files. It plays once unless 'loop' is true. To put it on the ground of a map, trace down and pass the hit position.")]
    private async Task<object> SpawnParticle(
        GLSceneViewer viewer,
        [Description("Particle system, such as particles/explosions_fx/explosion_basic.vpcf.")] string path,
        [Description("Position of control point 0.")] Vector3? position = null,
        [Description("Orientation of control point 0.")] Vector3? angles = null,
        [Description(ControlPointsDescription)] Dictionary<int, Vector3>? controlPoints = null,
        [Description("Random seed pinned for every replay, so every run plays the same.")][Range(0, 4095)] int? seed = null,
        [Description("Restart when finished.")] bool loop = false,
        [Description("Use its preview control points and model, as the particle viewer does.")] bool preview = false,
        CancellationToken cancellationToken = default)
    {
        var scene = viewer.Renderer.Scene;
        CheckControlPoints(controlPoints);

        // The loader adds the compiled suffix itself
        var fileName = path;

        if (fileName.EndsWith(GameFileLoader.CompiledFileSuffix, StringComparison.Ordinal))
        {
            fileName = fileName[..^GameFileLoader.CompiledFileSuffix.Length];
        }

        // Read before taking the GL context, which would stop rendering for the whole read
        var resource = await Task.Run(() => scene.RendererContext.FileLoader.LoadFileCompiled(fileName), cancellationToken).ConfigureAwait(false);

        if (resource?.DataBlock is not ParticleSystem system)
        {
            throw new ToolException($"This tab could not load '{path}' as a particle system. get_log may say why.");
        }

        var node = await WithGl(viewer, () =>
        {
            var spawned = new ParticleSceneNode(scene, system, preview: preview)
            {
                Name = path,
                Layers = [WorldLayer.Particles],
                Loop = loop,
                Transform = EntityTransformHelper.ToRigidTransformationMatrix(angles ?? Vector3.Zero, position ?? Vector3.Zero),
            };

            // The scene holds the preview model beside the system, so the model goes on the system's layer
            spawned.PreviewModel?.Layers = spawned.Layers;

            SetUpParticles(spawned, seed, controlPoints, restart: seed != null);
            scene.Add(spawned, true);
            SpawnedParticles.Add(spawned, null);

            // The constructor added the preview model before it had a layer, so it copies the layer state of the system
            spawned.PreviewModel?.LayerEnabled = spawned.LayerEnabled;

            return spawned;
        }, cancellationToken).ConfigureAwait(false);

        return new
        {
            Node = NodeIds.IdOf(node),
            SkippedRenderers = node.SkippedRendererClasses.Distinct().ToList(),
        };
    }

    [Tool("Change the particle systems in 'nodes', or every system of a 3D tab. A map entity that drives a control point resets it on the next frame. The playback buttons of a particle tab are sidebar controls.", Redraws = true)]
    private object SetParticles(
        GLSceneViewer viewer,
        [Description("Particle node ids from spawn_particle or get_particles.")] int[]? nodes = null,
        [Description("Random seed pinned for every replay, from the next restart. Each child derives its own from it. -1 unpins it, so each replay continues the random sequence of the last.")][Range(-1, 4095)] int? seed = null,
        [Description(ControlPointsDescription)] Dictionary<int, Vector3>? controlPoints = null,
        [Description("Restart the systems. Defaults to true with 'seed'.")] bool? restart = null,
        [Description("Remove the systems. Only those that spawn_particle added can be removed. Without 'nodes', removes all of them.")] bool remove = false)
    {
        CheckControlPoints(controlPoints);

        var targets = new List<ParticleSceneNode>();

        if (nodes != null)
        {
            var sceneNodes = AllNodes(viewer).ToHashSet();

            foreach (var id in nodes)
            {
                if (NodeById(sceneNodes, id) is not ParticleSceneNode node)
                {
                    throw new ToolException($"Node {id} is not a particle system.");
                }

                targets.Add(node);
            }
        }
        else
        {
            targets.AddRange(AllNodes(viewer).OfType<ParticleSceneNode>());
        }

        if (remove)
        {
            var removed = new List<ParticleSceneNode>();

            foreach (var node in targets)
            {
                if (SpawnedParticles.TryGetValue(node, out _))
                {
                    removed.Add(node);
                }
                else if (nodes != null)
                {
                    throw new ToolException($"spawn_particle did not add node {NodeIds.IdOf(node)}, so it cannot be removed.");
                }
            }

            viewer.Selection.Clear();

            foreach (var node in removed)
            {
                SpawnedParticles.Remove(node);
                node.Scene.Remove(node, true);
                node.Delete();

                if (node.PreviewModel is { } previewModel && previewModel.Scene.Remove(previewModel, true))
                {
                    previewModel.Delete();
                }
            }

            return new { Removed = removed.Select(NodeIds.IdOf).ToList() };
        }

        foreach (var node in targets)
        {
            SetUpParticles(node, seed, controlPoints, restart ?? seed != null);
        }

        return new { Nodes = targets.Select(NodeIds.IdOf).ToList() };
    }

    private static void CheckControlPoints(Dictionary<int, Vector3>? controlPoints)
    {
        if (controlPoints == null)
        {
            return;
        }

        foreach (var index in controlPoints.Keys)
        {
            if (index is < 0 or > MaxControlPoint)
            {
                throw new ArgumentException($"Control point {index} is out of the range 0 to {MaxControlPoint}.");
            }
        }
    }

    /// <param name="seed">The seed to pin, -1 to return to a new seed for each replay, or null to keep the current one.</param>
    private static void SetUpParticles(ParticleSceneNode node, int? seed, Dictionary<int, Vector3>? controlPoints, bool restart)
    {
        if (seed != null)
        {
            node.ParticleSimulation.PinRandomSeed(seed == -1 ? null : seed);
        }

        foreach (var (index, position) in controlPoints ?? [])
        {
            node.GetControlPoint(index).Position = position;
        }

        if (restart)
        {
            node.Restart();
        }
    }

    /// <summary>
    /// A video that record_video pipes raw frames into ffmpeg for. A frame of the 3D view is read back on the render
    /// thread into one of two pixel buffers, and copied out while the next frame renders. A writer thread feeds ffmpeg.
    /// </summary>
    private sealed class VideoRecording(string path, float timestep, int crf, bool window, int[]? region) : IDisposable
    {
        private readonly BlockingCollection<byte[]> queue = new(boundedCapacity: 3);
        private readonly ConcurrentBag<byte[]> spare = [];
        private readonly int[] pixelBuffers = new int[2];
        private int pendingBuffer;
        private Process? ffmpeg;
        private Task<string> errors = Task.FromResult(string.Empty);
        private Task writer = Task.CompletedTask;
        private (int Width, int Height) size;
        private byte[] view = [];
        private Size viewSize;

        public string Path => path;
        public bool Window => window;
        public int Frames { get; private set; }

        /// <summary>
        /// Reads back the frame the viewer just drew, on the render thread. The frame read before it is passed on now,
        /// and with <paramref name="last"/> this one too.
        /// </summary>
        public void Add(GLBaseControl viewer, bool last)
        {
            byte[]? previous;
            byte[]? current = null;

            using (viewer.MakeCurrent())
            {
                var frameSize = viewer.WindowPixelsSize ?? throw new ToolException("The viewer has nothing to capture yet.");
                CheckSize(frameSize);
                var length = frameSize.Width * frameSize.Height * 4;

                if (pixelBuffers[0] == 0)
                {
                    for (var i = 0; i < pixelBuffers.Length; i++)
                    {
                        pixelBuffers[i] = GraphicsDevice.CreateBuffer("RecordingPixels");
                        GL.NamedBufferStorage(pixelBuffers[i], length, IntPtr.Zero, BufferStorageFlags.MapReadBit);
                    }
                }

                var reading = pixelBuffers[Frames % pixelBuffers.Length];
                GL.BindBuffer(BufferTarget.PixelPackBuffer, reading);
                viewer.ReadWindowPixels(0);
                GL.BindBuffer(BufferTarget.PixelPackBuffer, 0);

                previous = pendingBuffer != 0 ? CopyOut(pendingBuffer, length) : null;

                if (last)
                {
                    current = CopyOut(reading, length);
                }

                pendingBuffer = last ? 0 : reading;
                Frames++;
            }

            if (previous != null)
            {
                Queue(previous);
            }

            if (current != null)
            {
                Queue(current);
            }
        }

        /// <summary>Reads back the frame the viewer just drew, on the render thread, for <see cref="AddWindow"/>.</summary>
        public unsafe void ReadView(GLBaseControl viewer)
        {
            using var lockedGl = viewer.MakeCurrent();
            var (width, height) = viewer.WindowPixelsSize ?? throw new ToolException("The viewer has nothing to capture yet.");

            if (view.Length != width * height * 4)
            {
                view = GC.AllocateUninitializedArray<byte>(width * height * 4);
            }

            viewSize = new Size(width, height);

            fixed (byte* pixels = view)
            {
                viewer.ReadWindowPixels((nint)pixels);
            }
        }

        /// <summary>Captures the visible window frame with the frame of <see cref="ReadView"/> over the 3D view, on the UI thread.</summary>
        public unsafe void AddWindow(GLBaseControl viewer)
        {
            var form = Program.MainForm;
            var hwnd = (HWND)form.Handle;
            RECT frame;
            PInvoke.DwmGetWindowAttribute(hwnd, DWMWINDOWATTRIBUTE.DWMWA_EXTENDED_FRAME_BOUNDS, &frame, (uint)sizeof(RECT)).ThrowOnFailure();

            var bounds = form.Bounds;
            var visible = Rectangle.FromLTRB(frame.left, frame.top, frame.right, frame.bottom);
            var glControl = viewer.GLControl ?? throw new ToolException("The viewer has nothing to capture yet.");
            var shown = glControl.RectangleToScreen(glControl.ClientRectangle);

            if (shown.Size != viewSize || !visible.Contains(shown))
            {
                throw new ToolException($"The 3D view renders {viewSize.Width}x{viewSize.Height} but shows {shown.Width}x{shown.Height} in the window. set_viewport without a size fits it.");
            }

            CheckSize((visible.Width, visible.Height));

            using var bitmap = new Bitmap(bounds.Width, bounds.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);

            using (var graphics = Graphics.FromImage(bitmap))
            {
                var dc = graphics.GetHdc();

                try
                {
                    if (!PInvoke.PrintWindow(hwnd, (HDC)dc, (PRINT_WINDOW_FLAGS)PInvoke.PW_RENDERFULLCONTENT))
                    {
                        throw new ToolException("PrintWindow could not capture the window.");
                    }
                }
                finally
                {
                    graphics.ReleaseHdc(dc);
                }
            }

            visible.Offset(-bounds.X, -bounds.Y);
            var pixels = Take(visible.Width * visible.Height * 4);
            var row = visible.Width * 4;
            var data = bitmap.LockBits(visible, ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppRgb);

            try
            {
                for (var y = 0; y < visible.Height; y++)
                {
                    new ReadOnlySpan<byte>((byte*)data.Scan0 + y * data.Stride, row).CopyTo(pixels.AsSpan(y * row));
                }
            }
            finally
            {
                bitmap.UnlockBits(data);
            }

            var viewRow = viewSize.Width * 4;
            var left = shown.X - frame.left;
            var top = shown.Y - frame.top;

            for (var y = 0; y < viewSize.Height; y++)
            {
                view.AsSpan(y * viewRow, viewRow).CopyTo(pixels.AsSpan((top + y) * row + left * 4));
            }

            Frames++;
            Queue(pixels);
        }

        /// <summary>Deletes the pixel buffers of <see cref="Add"/>, which pass on their last frame before a call ends. Call with the context current.</summary>
        public void DeletePixelBuffers()
        {
            foreach (var buffer in pixelBuffers)
            {
                GraphicsDevice.DeleteBuffer(buffer);
            }

            Array.Clear(pixelBuffers);
            pendingBuffer = 0;
        }

        public async Task Finish()
        {
            if (ffmpeg != null)
            {
                queue.CompleteAdding();
                await writer.ConfigureAwait(false);
                await ffmpeg.WaitForExitAsync().ConfigureAwait(false);

                if (ffmpeg.ExitCode != 0)
                {
                    throw new ToolException($"ffmpeg failed: {await errors.ConfigureAwait(false)}");
                }

                ffmpeg.Dispose();
                ffmpeg = null;
            }

            Dispose();
        }

        /// <summary>Ends the video after the frames already queued, without waiting for them.</summary>
        public void Dispose()
        {
            queue.CompleteAdding();
        }

        private void CheckSize((int Width, int Height) frameSize)
        {
            ffmpeg ??= Start(size = frameSize);

            if (frameSize != size)
            {
                throw new ToolException($"The frame size changed from {size.Width}x{size.Height} to {frameSize.Width}x{frameSize.Height}. set_viewport can hold it.");
            }
        }

        private byte[] Take(int length) => spare.TryTake(out var pixels) && pixels.Length == length ? pixels : GC.AllocateUninitializedArray<byte>(length);

        private unsafe byte[] CopyOut(int buffer, int length)
        {
            var pixels = Take(length);
            var mapped = GL.MapNamedBufferRange(buffer, IntPtr.Zero, length, BufferAccessMask.MapReadBit);
            new ReadOnlySpan<byte>((void*)mapped, length).CopyTo(pixels);
            GL.UnmapNamedBuffer(buffer);
            return pixels;
        }

        private void Queue(byte[] pixels)
        {
            try
            {
                queue.Add(pixels);
            }
            catch (InvalidOperationException)
            {
                throw new ToolException($"ffmpeg stopped reading frames: {(errors.Wait(TimeSpan.FromSeconds(5)) ? errors.Result : string.Empty)}");
            }
        }

        private void Write(Stream input)
        {
            try
            {
                foreach (var pixels in queue.GetConsumingEnumerable())
                {
                    input.Write(pixels);
                    spare.Add(pixels);
                }

                input.Close();
            }
            catch (IOException)
            {
                // ffmpeg quit, so adding a frame fails with its error
                queue.CompleteAdding();
            }
        }

        private Process Start((int Width, int Height) frameSize)
        {
            var fps = 1d / timestep;
            var crop = string.Empty;

            if (region != null)
            {
                var bounds = RegionBounds(region, frameSize.Width, frameSize.Height, nameof(region));
                crop = string.Create(CultureInfo.InvariantCulture, $"crop={bounds.Width}:{bounds.Height}:{bounds.Left}:{bounds.Top},");
            }

            var info = new ProcessStartInfo("ffmpeg")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardError = true,
            };

            foreach (var argument in (string[])[
                "-y", "-loglevel", "error",
                "-f", "rawvideo", "-pix_fmt", "bgra", "-s", $"{frameSize.Width}x{frameSize.Height}", "-framerate", fps.ToString("0.######", CultureInfo.InvariantCulture), "-i", "-",
                "-vf", $"{crop}crop=trunc(iw/2)*2:trunc(ih/2)*2",
                "-c:v", "libx264", "-crf", crf.ToString(CultureInfo.InvariantCulture), "-preset", "veryfast", "-g", Math.Round(fps).ToString(CultureInfo.InvariantCulture), "-pix_fmt", "yuv420p",
                "-movflags", "+faststart", path])
            {
                info.ArgumentList.Add(argument);
            }

            Process process;

            try
            {
                process = Process.Start(info)!;
            }
            catch (Win32Exception e)
            {
                throw new ToolException($"Could not start ffmpeg, which must be on the PATH: {e.Message}");
            }

            errors = process.StandardError.ReadToEndAsync();
            writer = Task.Factory.StartNew(() => Write(process.StandardInput.BaseStream), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            return process;
        }
    }
}
#endif
