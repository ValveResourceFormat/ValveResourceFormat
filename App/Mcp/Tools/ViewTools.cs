#if DEBUG
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SkiaSharp;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Viewers;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.Renderer.Utils;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.Utils;

namespace ValveResourceFormat.App.Mcp;

/// <summary>Tools that look at and move around what a tab renders.</summary>
internal sealed class ViewTools(Application app, TabFinder tabFinder, ViewerFinder viewerFinder, SceneObjects sceneObjects, McpTools tools)
{
    /// <summary>Cameras saved by name for the camera tool, with exact values instead of the rounded numbers in its replies.</summary>
    private readonly Dictionary<string, SavedCamera> SavedCameras = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="Location">Position in world units.</param>
    /// <param name="Angles">Pitch, yaw and roll in degrees.</param>
    /// <param name="FieldOfView">Field of view in degrees.</param>
    private readonly record struct SavedCamera(Vector3 Location, Vector3 Angles, float FieldOfView);

    [Tool("Describe a tab without selecting it: its file, its viewer and the tools specific to that viewer. A 3D tab adds the camera, its scenes, and the map with its entity count.")]
    private async Task<object> GetInfo(
        [Description("Tab id. Defaults to the active tab.")] int? tab = null,
        CancellationToken cancellationToken = default)
    {
        var (found, viewer, description) = await app.OnUi(() =>
        {
            var found = tabFinder.Find(tab);
            return (found, TabFinder.GetViewer(found), tabFinder.Describe(found));
        }, cancellationToken).ConfigureAwait(false);

        if (viewer == null)
        {
            return description;
        }

        description = McpJson.Merge(description, new { Tools = tools.GetNamesFor(viewer) });

        if (viewer is not GLSceneViewer sceneViewer)
        {
            return description;
        }

        var scene = await viewerFinder.Run(found, viewer, () => DescribeScene(sceneViewer), cancellationToken).ConfigureAwait(false);
        return McpJson.Merge(description, scene);
    }

    /// <summary>Describes the camera, the scenes and the map. Viewer thread only.</summary>
    private object DescribeScene(GLSceneViewer viewer) => new
    {
        Camera = DescribeCamera(viewer, viewer.DrawnSize),
        Scenes = viewer.Renderer.Scenes.Select(scene => new
        {
            Nodes = scene.AllNodes.Count(),
            SpawnGroup = SceneObjects.FindSpawnGroup(viewer, scene)?.MapName,
            Sky = McpJson.Flag(scene.WorldGroup != null),
        }).ToList(),
        Map = (viewer as GLWorldViewer)?.Map?.Name,
        Entities = sceneObjects.FindEntities(viewer)?.Count,
    };

    [Tool("Capture what a tab renders: a 3D view as the window shows it without the overlay text, or a whole texture, image or graph. Returns a downscaled JPEG. 'path' also writes the full resolution PNG, or with a .raw path the BGRA pixels, top row first, and then no JPEG.", Viewer = typeof(GLBaseControl))]
    private async Task<object> Screenshot(
        [Description("Tab id. Defaults to the active tab.")] int? tab = null,
        [Description("Absolute path of a .png or .raw file for the full resolution capture.")] string? path = null,
        [Description("Extra frames to render first, so auto exposure can settle.")][Range(0, 300)] int settleFrames = 2,
        [Description("On a model, mesh or material tab, draw only the object on a transparent background, as image export does. The inline JPEG shows transparency as black.")] bool transparent = false,
        [Description("Crop to [x, y, width, height] in render pixels from the top left.")] int[]? region = null,
        [Description("Shrink factor applied after 'region', to the PNG and the JPEG.")][Range(0.01d, 1d)] float scale = 1f,
        [Description("On a 3D tab, skip post processing as CS2 does with r_csgo_postprocess_enable 0: the output is sRGB(saturate(linear color * exposure)), with the exposure of get_render_stats and no exposure bias, bloom, tonemapping, color correction, gamma or dither. Depth of field stays.")] bool raw = false,
        CancellationToken cancellationToken = default)
    {
        ImageTools.RequireAbsolute(path, nameof(path));

        var (found, viewer) = await viewerFinder.Find<GLBaseControl>(tab, cancellationToken).ConfigureAwait(false);

        if (raw && viewer is not GLSceneViewer)
        {
            throw new ArgumentException("'raw' needs a 3D tab, which has post processing.");
        }

        var size = await viewerFinder.ShowPicture(found, viewer, cancellationToken).ConfigureAwait(false);

        using var captured = await viewerFinder.RunFrames(found, viewer, token => Capture(viewer, 1 + settleFrames, size, transparent, raw, token), cancellationToken).ConfigureAwait(false);

        // The window would otherwise keep showing the raw frame when nothing else draws the view
        if (raw)
        {
            await viewerFinder.Redraw(found, viewer, size, cancellationToken).ConfigureAwait(false);
        }

        using var cropped = region == null ? null : ImageTools.Crop(captured, region);
        using var scaled = scale < 1f ? ImageTools.Shrink(cropped ?? captured, scale) : null;
        var bitmap = scaled ?? cropped ?? captured;

        if (path != null && path.EndsWith(".raw", StringComparison.OrdinalIgnoreCase))
        {
            await File.WriteAllBytesAsync(path, bitmap.Bytes, cancellationToken).ConfigureAwait(false);
            return new { bitmap.Width, bitmap.Height, Path = path };
        }

        return await ImageTools.CreateReply(bitmap, path, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Draws frames and reads the last one. Viewer thread only.</summary>
    private static async Task<SKBitmap> Capture(GLBaseControl viewer, int count, Size size, bool transparent, bool raw, CancellationToken cancellationToken)
    {
        var postprocess = (viewer as GLSceneViewer)?.Renderer.Postprocess;

        try
        {
            postprocess?.RawOutput = raw;
            return await viewer.CaptureFrame(count, size, isCopy: transparent, cancellationToken);
        }
        finally
        {
            postprocess?.RawOutput = false;
        }
    }

    [Tool("Read the camera of a 3D tab, move it at once, or save it by name. 'viewport' is the pixel size of the render area that pick reads.", Viewer = typeof(GLSceneViewer))]
    private async Task<object> Camera(
        [Description("Tab id. Defaults to the active tab.")] int? tab = null,
        [Description("World position to move to.")] Vector3? position = null,
        [Description("[pitch, yaw, roll] degrees to face, pitch positive downwards. Pitch clamps to 90 either way, and roll is always 0.")] Vector3? angles = null,
        [Description("World point to face, instead of 'angles'.")] Vector3? lookAt = null,
        [Description("Field of view in degrees.")][Range(1d, 170d)] float? fov = null,
        [Description("Saved camera to move to first, with its field of view. The other arguments then change it.")] string? restore = null,
        [Description("Name to save the camera under after the move, for any tab, until the viewer quits. It restores exactly.")] string? save = null,
        CancellationToken cancellationToken = default)
    {
        var (found, viewer) = await viewerFinder.Find<GLSceneViewer>(tab, cancellationToken).ConfigureAwait(false);

        // The tab gets selected also when the arguments are wrong together
        var size = await viewerFinder.Show(found, viewer, cancellationToken).ConfigureAwait(false);

        if (angles != null && lookAt != null)
        {
            throw new ArgumentException("Pass 'angles' or 'look_at', not both.");
        }

        SavedCamera? restored = restore == null ? null : FindSavedCamera(restore);
        var moves = restore != null || position != null || angles != null || lookAt != null;

        var (moved, described) = await viewerFinder.Run(found, viewer, () =>
        {
            var camera = viewer.Input.Camera;

            if (restored is { } saved)
            {
                MoveCamera(viewer, saved.Location, angles: null, lookAt: null, saved.FieldOfView);
                camera.SetFromQAngle(saved.Angles);
            }

            MoveCamera(viewer, position, angles, lookAt, fov);

            // An orbiting camera is placed from its point and distance in every frame
            if (moves && viewer.Input.OrbitTarget is { } orbitTarget)
            {
                camera.RecalculateDirectionVectors();
                viewer.Input.OrbitTarget = lookAt ?? camera.Location + camera.Forward * Vector3.Distance(camera.Location, orbitTarget);
            }

            return (new SavedCamera(camera.Location, camera.GetQAngle(), camera.FieldOfView), DescribeCamera(viewer, size));
        }, cancellationToken).ConfigureAwait(false);

        if (save != null)
        {
            SavedCameras[save] = moved;
        }

        // Reading or saving the camera leaves the view as it was
        if (moves || fov != null)
        {
            await viewerFinder.Redraw(found, viewer, size, cancellationToken).ConfigureAwait(false);
        }

        return described;
    }

    [Tool("Render a tab at an exact pixel size, capped to the window, so screenshots of two builds compare. Pass no size to follow the window again.", Viewer = typeof(GLBaseControl))]
    private async Task<object> SetViewport(
        [Description("Tab id. Defaults to the active tab.")] int? tab = null,
        [Description("Render width in pixels.")][Range(1, int.MaxValue)] int? width = null,
        [Description("Render height in pixels.")][Range(1, int.MaxValue)] int? height = null,
        CancellationToken cancellationToken = default)
    {
        var (found, viewer) = await viewerFinder.Find<GLBaseControl>(tab, cancellationToken).ConfigureAwait(false);

        // The tab gets selected also when the arguments are wrong together
        await viewerFinder.Show(found, viewer, cancellationToken).ConfigureAwait(false);

        if (width == null != (height == null))
        {
            throw new ArgumentException("Pass both 'width' and 'height', or neither to follow the window.");
        }

        Size? wanted = null;

        if (width != null && height != null)
        {
            wanted = new Size(width.Value, height.Value);

            var isFullscreen = await app.OnUi(() => app.Windows[0].FullscreenView != null, cancellationToken).ConfigureAwait(false);

            // In fullscreen the display caps the size, also while the window is minimized
            if (!isFullscreen)
            {
                await viewerFinder.RestoreWindow(cancellationToken).ConfigureAwait(false);
            }
        }

        await app.OnUi(() =>
        {
            TabFinder.GetView(found)?.FixedSize = wanted;
            return true;
        }, cancellationToken).ConfigureAwait(false);

        var size = await viewerFinder.Show(found, viewer, cancellationToken).ConfigureAwait(false);

        if (size.IsEmpty)
        {
            throw new ToolException("The viewer has no render area yet.");
        }

        await viewerFinder.Redraw(found, viewer, size, cancellationToken).ConfigureAwait(false);
        return new { size.Width, size.Height };
    }

    private SavedCamera FindSavedCamera(string name)
    {
        if (SavedCameras.TryGetValue(name, out var saved))
        {
            return saved;
        }

        var names = SavedCameras.Count == 0 ? "No cameras are saved" : $"The saved cameras are {string.Join(", ", SavedCameras.Keys)}";
        throw new ToolException($"No camera is saved as '{name}'. {names}.");
    }

    /// <summary>Moves the camera at once. Viewer thread only.</summary>
    public static void MoveCamera(GLSceneViewer viewer, Vector3? position, Vector3? angles, Vector3? lookAt, float? fov)
    {
        var camera = viewer.Input.Camera;

        if (position != null || angles != null || lookAt != null)
        {
            // Ends walking, and a glide, which would show another place
            viewer.Input.SaveCameraForTransition(transitionDuration: 0f);
        }

        if (position is { } location)
        {
            camera.SetLocation(location);
        }

        if (fov is { } fieldOfView)
        {
            viewer.SetFieldOfView(fieldOfView);
        }

        if (lookAt is { } target)
        {
            camera.LookAt(target);
        }
        else if (angles is { } facing)
        {
            camera.SetFromQAngle(new Vector3(MathUtils.Wrap(facing.X, -180f, 180f), facing.Y, 0f));
            camera.ClampRotation();
        }
    }

    [Tool("Move the camera of a 3D tab at once to frame an entity, a node or a box, or the whole scene with none of them.", Viewer = typeof(GLSceneViewer))]
    private async Task<object> Frame(
        [Description("Tab id. Defaults to the active tab.")] int? tab = null,
        [Description("Entity id.")] int? entity = null,
        [Description("Node id.")] int? node = null,
        [Description("One corner of a world box, with 'max'.")] Vector3? min = null,
        [Description("Opposite corner of the box.")] Vector3? max = null,
        [Description("Also select the entity or node and enable its layer and physics group. 'selected' is its node id.")] bool select = false,
        CancellationToken cancellationToken = default)
    {
        var (found, viewer) = await viewerFinder.Find<GLSceneViewer>(tab, cancellationToken).ConfigureAwait(false);

        // The tab gets selected also when the arguments are wrong together
        var size = await viewerFinder.Show(found, viewer, cancellationToken).ConfigureAwait(false);
        var hasBox = min != null || max != null;
        var hasObject = entity != null || node != null;

        if ((entity != null && node != null) || (hasObject && hasBox))
        {
            throw new ArgumentException("Pass one of 'entity', 'node' or 'min' with 'max'.");
        }

        if (min == null != (max == null))
        {
            throw new ArgumentException("Pass both 'min' and 'max'.");
        }

        var described = await viewerFinder.Run(found, viewer, () =>
        {
            SceneNode? framed = null;
            AABB bounds;

            if (entity != null)
            {
                var entities = sceneObjects.FindEntities(viewer) ?? throw new ToolException("'entity' needs a map tab.");
                (framed, bounds) = viewer.FindPlace(entities[entity.Value].Data);
            }
            else if (node != null)
            {
                framed = sceneObjects.FindNode(viewer, node.Value);
                bounds = CameraPlacement.FocusBounds(framed);
            }
            else if (min != null && max != null)
            {
                bounds = new AABB(Vector3.Min(min.Value, max.Value), Vector3.Max(min.Value, max.Value));
            }
            else
            {
                bounds = GetShownBounds(viewer) ?? throw new ToolException("Nothing in the scene has bounds to frame.");
            }

            var selected = select ? framed : null;

            if (selected != null)
            {
                Select(viewer, selected);
            }

            PlaceCamera(viewer, bounds, size);

            return new
            {
                Camera = DescribeCamera(viewer, size),
                bounds.Center,
                bounds.Size,
                Selected = selected == null ? (int?)null : sceneObjects.IdOf(selected),
            };
        }, cancellationToken).ConfigureAwait(false);

        await viewerFinder.Redraw(found, viewer, size, cancellationToken).ConfigureAwait(false);
        return described;
    }

    /// <summary>Selects a node, also in a view where clicks select nothing, and reveals the node in a map. Viewer thread only.</summary>
    private static void Select(GLSceneViewer viewer, SceneNode node)
    {
        if (viewer.Selection is { } selection)
        {
            selection.Click(node);
        }
        else
        {
            viewer.SelectedNodes.Select(node);
        }

        (viewer as GLWorldViewer)?.Reveal([node]);
    }

    /// <summary>Gets the bounds of all shown nodes outside of the 3D sky, or null without any. Viewer thread only.</summary>
    private static AABB? GetShownBounds(GLSceneViewer viewer)
    {
        AABB? bounds = null;

        foreach (var scene in viewer.Renderer.Scenes)
        {
            if (scene.WorldGroup != null)
            {
                continue;
            }

            foreach (var node in scene.AllNodes)
            {
                var longestSide = node.BoundingBox.Size.MaxComponent();

                if (!node.LayerEnabled || !node.Visible || longestSide <= 0f || longestSide >= 1e6f)
                {
                    continue;
                }

                var nodeBounds = node.BoundingBox.Transform(scene.ToViewerWorld);
                bounds = bounds?.Union(nodeBounds) ?? nodeBounds;
            }
        }

        return bounds;
    }

    /// <summary>Moves the camera at once to a place from which the bounds fill the view. Viewer thread only.</summary>
    private static void PlaceCamera(GLSceneViewer viewer, AABB bounds, Size size)
    {
        // A view that was hidden gets its size only with the next frame
        if (!size.IsEmpty)
        {
            viewer.Input.Camera.SetViewportSize(size.Width, size.Height);
        }

        viewer.Input.FocusOnBounds(bounds);
        viewer.Input.SaveCameraForTransition(transitionDuration: 0f);

        if (viewer.Input.OrbitMode)
        {
            viewer.Input.OrbitTarget = bounds.Center;
        }
    }

    /// <summary>Describes the camera for a reply. Viewer thread only.</summary>
    /// <param name="viewer">Viewer with the camera.</param>
    /// <param name="viewport">Size of the view in pixels, or empty when it is not known yet.</param>
    private static object DescribeCamera(GLSceneViewer viewer, Size viewport)
    {
        var camera = viewer.Input.Camera;
        var angles = camera.GetQAngle();

        return new
        {
            Position = camera.Location,
            Angles = new Vector3(MathUtils.Wrap(angles.X, -180f, 180f), MathUtils.Wrap(angles.Y, -180f, 180f), MathUtils.Wrap(angles.Z, -180f, 180f)),
            Fov = camera.FieldOfView,
            Forward = EntityTransformHelper.EulerAnglesToForwardDirection(angles),
            Viewport = viewport.IsEmpty ? null : new[] { viewport.Width, viewport.Height },
        };
    }
}
#endif
