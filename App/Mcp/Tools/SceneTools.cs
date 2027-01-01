#if DEBUG
using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Viewers;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.Renderer.Editor.Picking;
using ValveResourceFormat.Renderer.Entities;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.Utils;

namespace ValveResourceFormat.App.Mcp;

/// <summary>Tools that find what a 3D view draws at a pixel, and what stands in the way of a ray.</summary>
internal sealed class SceneTools(Application app, TabFinder tabFinder, ViewerFinder viewerFinder, SceneObjects sceneObjects)
{
    public enum PickAction
    {
        None,
        Select,
        Add,
        Open,
        Details,
        Clear,
    }

    /// <param name="Reply">Description of what was hit.</param>
    /// <param name="File">File to open, or null for none and for another action.</param>
    /// <param name="Details">Object for the details panel, or null for none and for another action.</param>
    private sealed record PickedObject(object Reply, FileToOpen? File = null, ObjectDescription? Details = null);

    [Tool("Identify what a 3D tab draws at a pixel: the node, its entity id, the mesh and materials, and the world position and distance from the depth buffer. Pixels start at the top left of the render area, whose size camera returns as 'viewport'.", Viewer = typeof(GLSceneViewer))]
    private async Task<object> Pick(
        [Description("Tab id. Defaults to the active tab.")] int? tab = null,
        [Description("Pixel X. Defaults to the centre.")] int? x = null,
        [Description("Pixel Y. Defaults to the centre.")] int? y = null,
        [Description("select replaces the selection. add toggles the node in it, but in a model it selects only that node. open opens the node in its own tab and returns that tab. details opens its details panel. clear removes the selection and reads no pixel. Screenshots outline selected nodes, and show the debug geometry of a selected light probe or envmap.")] PickAction action = PickAction.None,
        CancellationToken cancellationToken = default)
    {
        var (found, viewer) = await viewerFinder.Find<GLSceneViewer>(tab, cancellationToken).ConfigureAwait(false);
        var size = await viewerFinder.Show(found, viewer, cancellationToken).ConfigureAwait(false);

        if (action == PickAction.Clear)
        {
            await viewerFinder.Run(found, viewer, () =>
            {
                viewer.SelectedNodes.Clear();
                return true;
            }, cancellationToken).ConfigureAwait(false);

            await viewerFinder.Redraw(found, viewer, size, cancellationToken).ConfigureAwait(false);
            return new { Cleared = true };
        }

        if (size.IsEmpty)
        {
            return new { Hit = false };
        }

        var pixel = new Point(x ?? size.Width / 2, y ?? size.Height / 2);

        if (!new Rectangle(Point.Empty, size).Contains(pixel))
        {
            throw new ToolException($"Pixel ({pixel.X}, {pixel.Y}) is outside the {size.Width}x{size.Height} render area.");
        }

        var firstLine = Log.Count;
        var picked = await viewerFinder.RunFrames(found, viewer, token => viewer.Pick(pixel, size, result => Act(viewer, pixel, size, result, action), token), cancellationToken).ConfigureAwait(false);

        if (action == PickAction.Open)
        {
            return await OpenFile(found, picked.File, firstLine, cancellationToken).ConfigureAwait(false);
        }

        if (picked.Details is { } details)
        {
            await app.OnUi(() =>
            {
                (TabFinder.GetView(found) as WorldView)?.OpenDetails(details);
                return true;
            }, cancellationToken).ConfigureAwait(false);
        }

        if (action != PickAction.None)
        {
            await viewerFinder.Redraw(found, viewer, size, cancellationToken).ConfigureAwait(false);
        }

        return picked.Reply;
    }

    /// <summary>Acts on what was hit as a click does, and describes the object. Viewer thread only.</summary>
    private PickedObject Act(GLSceneViewer viewer, Point pixel, Size size, PickResult result, PickAction action)
    {
        var selection = viewer.Selection;

        if (result.HitNothing && action != PickAction.None)
        {
            selection?.Selected.Clear();
        }

        if (viewer.Renderer.FindPickedNode(result) is not { } node)
        {
            return new PickedObject(new { Hit = false });
        }

        bool? isSelected = null;

        if (action is PickAction.Select or PickAction.Add)
        {
            selection?.Click(node, isAdded: action == PickAction.Add);
            isSelected = viewer.SelectedNodes.Nodes.Contains(node);
        }

        var position = viewer.Renderer.Unproject(node.Scene, pixel.X / (float)size.Width, pixel.Y / (float)size.Height, result.Depth);

        var reply = new
        {
            Hit = true,
            Position = position,
            Distance = position == null ? (float?)null : Vector3.Distance(viewer.Renderer.Camera.Location, position.Value),
            Node = sceneObjects.DescribeNode(viewer, sceneObjects.FindEntities(viewer), node),
            Mesh = SceneObjects.DescribeMesh(node, result.Pixel.MeshId),
            Selected = isSelected,
        };

        return action switch
        {
            PickAction.Open => new PickedObject(reply, File: selection?.FindFile(result)),
            PickAction.Details => new PickedObject(reply, Details: selection?.DescribeNode?.Invoke(node)),
            _ => new PickedObject(reply),
        };
    }

    /// <summary>Opens the file of a picked object in a new tab, and describes the tab.</summary>
    /// <param name="tab">Tab with the object.</param>
    /// <param name="fileToOpen">File to open, or null when the object has none.</param>
    /// <param name="firstLine">Number of the first line of the log to add to the error when nothing opens.</param>
    /// <param name="cancellationToken">Token of the tool.</param>
    private async Task<object> OpenFile(Tab tab, FileToOpen? fileToOpen, int firstLine, CancellationToken cancellationToken)
    {
        const string What = "what is under that pixel";
        Tab? opened = null;

        if (fileToOpen is { } file)
        {
            opened = await app.RunJob($"Open {file.Path}", async job =>
            {
                tabFinder.RequireOpen(tab);
                var shown = TabFinder.GetShown(tab);

                // Keeps the context open when the tab closes meanwhile
                using var child = shown.Context!.CreateChild();
                return await app.OpenNamedFileAsync(file.Path, shown.Context, shown, job, file.Start);
            }, cancellationToken).ConfigureAwait(false);
        }

        if (opened == null)
        {
            var messages = Log.ReadFrom(firstLine).Where(static line => line.Category >= Log.Category.WARN).Select(static line => line.Message);
            throw new ToolException($"The viewer opened nothing for {What}. {string.Join(' ', messages)}");
        }

        return await tabFinder.WaitForOpened(opened, What, cancellationToken).ConfigureAwait(false);
    }

    [Tool("Trace a ray, or sweep a box, against what the player collides with in a 3D tab: the static world and solid entities such as doors. A hit without an entity is the world.", Viewer = typeof(GLSceneViewer))]
    private async Task<object> Trace(
        [Description("Tab id. Defaults to the active tab.")] int? tab = null,
        [Description("Start point. Defaults to the camera position, which the reply then gives.")] Vector3? from = null,
        [Description("Direction. Defaults to the camera view direction.")] Vector3? direction = null,
        [Description("End point, instead of 'direction'.")] Vector3? to = null,
        [Description("World units to trace along 'direction'.")][Range(0, double.MaxValue, MinimumIsExclusive = true)] float maxDistance = 65536f,
        [Description("Half extents of a box to sweep. The player box is [16, 16, 36].")] Vector3? hull = null,
        [Description("Also stop at enabled trigger volumes.")] bool triggers = false,
        CancellationToken cancellationToken = default)
    {
        var (found, viewer) = await viewerFinder.Find<GLSceneViewer>(tab, cancellationToken).ConfigureAwait(false);

        if (to != null && direction != null)
        {
            throw new ArgumentException("Pass 'direction' or 'to', not both.");
        }

        if (direction == Vector3.Zero)
        {
            throw new ArgumentException("'direction' must not be zero.");
        }

        if (hull is { } extents && Vector3.Min(extents, Vector3.Zero) != Vector3.Zero)
        {
            throw new ArgumentException("'hull' half extents must not be negative.");
        }

        return await viewerFinder.Run(found, viewer, () =>
        {
            var camera = viewer.Input.Camera;
            var start = from ?? camera.Location;
            var forward = direction ?? EntityTransformHelper.EulerAnglesToForwardDirection(camera.GetQAngle());
            var end = to ?? start + MathUtils.SafeNormalize(forward) * maxDistance;
            var hit = TraceScene(viewer.Renderer.EntitySystem, start, end, hull, triggers);

            return DescribeTrace(viewer, hit, from == null ? start : null);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Finds the first obstacle on a line. Viewer thread only.</summary>
    /// <param name="entities">Entities with the collision of the world.</param>
    /// <param name="start">Start of the line.</param>
    /// <param name="end">End of the line.</param>
    /// <param name="hull">Half extents of a box to move along the line, or null for a ray.</param>
    /// <param name="hitsTriggers">Whether enabled triggers are obstacles too.</param>
    private static Rubikon.TraceResult TraceScene(EntitySystem entities, Vector3 start, Vector3 end, Vector3? hull, bool hitsTriggers)
    {
        Rubikon.TraceResult hit;

        if (hull is { } extents)
        {
            hit = entities.PhysicsWorld.TraceAABB(start, end, extents, CollisionGroup.Player, detectStartSolid: true);
            entities.TraceAABB(start, end, extents, detectStartSolid: true, ref hit);
        }
        else
        {
            hit = entities.PhysicsWorld.TraceRay(start, end, CollisionGroup.Player);
            entities.TraceRay(start, end, CollisionGroup.Player, ref hit);
        }

        if (!hitsTriggers)
        {
            return hit;
        }

        foreach (var trigger in entities.Entities.OfType<BaseTrigger>())
        {
            if (trigger is not { IsEnabled: true, IsRemoved: false, Collider: { IsEmpty: false } collider })
            {
                continue;
            }

            var triggerHit = hull is { } box
                ? collider.TraceAABB(start, end, box, detectStartSolid: true)
                : collider.TraceRay(start, end, CollisionGroup.Player);

            triggerHit.HitEntity = trigger;
            hit.MinimizeWith(triggerHit);
        }

        return hit;
    }

    /// <summary>Describes a trace for the reply. Viewer thread only.</summary>
    /// <param name="viewer">Viewer with the entities.</param>
    /// <param name="hit">Result of the trace.</param>
    /// <param name="from">Start to add, or null when the caller gave it.</param>
    private object DescribeTrace(GLSceneViewer viewer, Rubikon.TraceResult hit, Vector3? from)
    {
        if (!hit.Hit)
        {
            return new { Hit = false, From = from, StartSolid = McpJson.Flag(hit.StartSolid) };
        }

        return new
        {
            Hit = true,
            From = from,
            Position = hit.HitPosition,
            Normal = hit.HitNormal,
            hit.Distance,
            StartSolid = McpJson.Flag(hit.StartSolid),
            Entity = hit.HitEntity == null ? null : DescribeHitEntity(viewer, hit.HitEntity),
        };
    }

    /// <summary>Describes an entity of the map as find_entities does. One without an id only has a class.</summary>
    private object DescribeHitEntity(GLSceneViewer viewer, BaseEntity entity)
    {
        var entities = sceneObjects.FindEntities(viewer);

        if (entities?.IdOf(entity.Data) is not { } id)
        {
            return new { Class = entity.GetType().Name };
        }

        return entities.Read(id, viewer.Renderer.EntitySystem.SpawnGroupManager, entity).Describe();
    }
}
#endif
