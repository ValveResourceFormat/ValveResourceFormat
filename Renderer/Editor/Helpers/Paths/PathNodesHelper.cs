using ValveResourceFormat.IO.Fgd;
using ValveResourceFormat.Renderer.Editor.Entities;
using ValveResourceFormat.Renderer.SceneNodes;

namespace ValveResourceFormat.Renderer.Editor.Helpers;

/// <summary>A circle at each node of a path.</summary>
internal sealed class PathNodesHelper(IHelperOwner owner) : EntityHelper(owner, new HelperDeclaration { Name = "path_nodes" })
{
    private const string MaterialName = "materials/tools/handle_edged_circle.vmat";

    // Half widths in world units, and in pixels up close
    private const float Size = 3f;
    private const float MaxScreenSize = 6f;

    // World units past the radius of a rope, to draw over the rope end models
    private const float DepthOffset = 4f;

    /// <inheritdoc/>
    public override bool HiddenInGameObjectsOnly => true;

    /// <inheritdoc/>
    public override bool IsToolShape => true;

    /// <inheritdoc/>
    public override void AddToScene()
    {
        var scene = Owner.Scene;

        if (scene.RendererContext.FileLoader.LoadFileCompiled(MaterialName) is not { } resource)
        {
            return;
        }

        var depthOffset = GetFloatKey("radius") + DepthOffset;

        foreach (var node in PathSpline.ReadNodes(Owner, includeClosingNode: false))
        {
            Owner.AddNode(new SpriteSceneNode(scene, scene.RendererContext, resource, node.Position)
            {
                Layers = [HammerEntityVisuals.MarkerLayer],
                Name = MaterialName,
                Flags = ObjectTypeFlags.NoShadows,
                Size = Size,
                MaxScreenSize = MaxScreenSize,
                DepthOffset = depthOffset,
            });
        }
    }
}
