using System.Collections.Immutable;
using System.Linq;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.Renderer.Editor;
using ValveResourceFormat.Renderer.Editor.Collision;
using ValveResourceFormat.Renderer.SceneNodes;
using ValveResourceFormat.UI.Controls;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Collision of the main scene, whose kinds the user shows and hides. All methods are for the viewer thread.</summary>
internal sealed class CollisionFilter
{
    private readonly Renderer.Renderer Renderer;
    private readonly ToolsVisibility Tools;

    /// <summary>Checked paths on the viewer thread, published as <see cref="Checked"/>.</summary>
    private ImmutableHashSet<string> CheckedPaths = [];

    /// <summary>Kinds of collision in the scene as a tree, set at the end of the load.</summary>
    public CheckItems Items { get; private set; } = new([]);

    /// <summary>Paths of the shown <see cref="Items"/>.</summary>
    public ViewerValue<ImmutableHashSet<string>> Checked { get; }

    /// <summary>Whether collision and the shapes of tools materials are drawn opaque.</summary>
    public ViewerValue<bool> IsOpaque { get; }

    /// <summary>Whether the scene has shapes for <see cref="IsOpaque"/>, set at the end of the load.</summary>
    public bool HasShapes { get; private set; }

    /// <param name="values">Values of the viewer.</param>
    /// <param name="renderer">Renderer with the main scene.</param>
    /// <param name="tools">Filter that shows the chosen kinds.</param>
    public CollisionFilter(ViewerValues values, Renderer.Renderer renderer, ToolsVisibility tools)
    {
        Renderer = renderer;
        Tools = tools;
        Checked = values.Add(() => CheckedPaths, Show);
        IsOpaque = values.Add(() => Tools.OpaqueCollision, SetOpaque);
    }

    /// <summary>Lists the collision of the scene. Call at the end of the load.</summary>
    /// <param name="isShown">Whether all kinds show at the start.</param>
    public void List(bool isShown = false)
    {
        var nodes = Renderer.Scene.AllNodes;
        var labels = ToolsVisibility.GetCollisionLabels(nodes);

        Items = new CheckItems(labels, _ => isShown, out var checkedPaths);
        HasShapes = labels.Length > 0 || nodes.Any(static node => node is ShapeSceneNode { ToolsMaterial: not null });
        Show(checkedPaths);
    }

    private void Show(ImmutableHashSet<string> paths)
    {
        CheckedPaths = paths;
        Tools.ShownCollision = paths;
        Apply();
    }

    /// <summary>Checks the first label of each hidden node, with everything below.</summary>
    /// <param name="nodes">Nodes to show, of which only collision is changed.</param>
    public void Reveal(IEnumerable<SceneNode> nodes)
    {
        PhysSceneNode[] hiddenNodes = [.. nodes.OfType<PhysSceneNode>().Where(static node => !node.Enabled)];

        if (hiddenNodes.Length == 0)
        {
            return;
        }

        var paths = CheckedPaths;

        foreach (var node in hiddenNodes)
        {
            paths = Items.Check(paths, node.CollisionLabels[0], isChecked: true);
        }

        Show(paths);
    }

    private void SetOpaque(bool isOpaque)
    {
        Tools.OpaqueCollision = isOpaque;
        Apply();
    }

    /// <summary>Applies the choices to all nodes, also to new ones.</summary>
    public void Apply() => Tools.ApplyCollisionVisibility(Renderer.Scene.AllNodes);
}
