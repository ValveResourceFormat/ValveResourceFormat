using System.Collections.Frozen;
using System.Collections.Immutable;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.Renderer.Editor;
using ValveResourceFormat.Renderer.Materials;
using ValveResourceFormat.Renderer.SceneNodes;
using ValveResourceFormat.UI.Controls;

namespace ValveResourceFormat.App.Viewers;

/// <summary>
/// The <see cref="ToolBrushGroups"/> of the tools materials in a map, which the user shows and hides.
/// A group with brushes of several entity classes has an item below for each class.
/// </summary>
internal sealed class ToolBrushFilter
{
    private readonly ToolsVisibility Tools;

    /// <summary>Brushes that each path hides. A null class stands for all classes of the group.</summary>
    private readonly Dictionary<string, (string Group, string? EntityClass)> BrushesByPath = new(StringComparer.Ordinal);

    /// <summary>Checked paths on the viewer thread, published as <see cref="Checked"/>.</summary>
    private ImmutableHashSet<string> CheckedPaths = [];

    /// <summary>Groups of the tools materials as a tree, set at the end of the load.</summary>
    public CheckItems Items { get; private set; } = new([]);

    /// <summary>Paths of the shown <see cref="Items"/>.</summary>
    public ViewerValue<ImmutableHashSet<string>> Checked { get; }

    /// <param name="values">Values of the viewer.</param>
    /// <param name="tools">Filter that hides the chosen brushes.</param>
    public ToolBrushFilter(ViewerValues values, ToolsVisibility tools)
    {
        Tools = tools;
        Checked = values.Add(() => CheckedPaths, Show);
    }

    /// <summary>Lists the groups, and shows those that are not hidden by default. Call at the end of the load, on the viewer thread.</summary>
    /// <param name="nodes">Nodes of all scenes of the map.</param>
    public void List(IEnumerable<SceneNode> nodes)
    {
        var paths = new List<string>();

        foreach (var (group, entityClasses) in FindEntityClasses(nodes))
        {
            // Hides the tools materials without a group
            BrushesByPath.TryAdd(ToolBrushGroups.RootGroup, (ToolBrushGroups.RootGroup, null));

            if (entityClasses.Count == 1)
            {
                BrushesByPath.Add(group, (group, null));
                paths.Add(group);
                continue;
            }

            foreach (var entityClass in entityClasses)
            {
                var path = $"{group}/{entityClass}";
                BrushesByPath.Add(path, (group, entityClass));
                paths.Add(path);
            }
        }

        paths.Sort(StringComparer.Ordinal);
        Items = new CheckItems(paths, static _ => true, out var checkedPaths);

        foreach (var group in ToolBrushGroups.HiddenByDefault)
        {
            // The groups around stay checked
            checkedPaths = Items.Check(checkedPaths, group, isChecked: false);
        }

        Show(checkedPaths);
    }

    /// <summary>Finds the classes of the entities whose brushes use each group of tools materials.</summary>
    private static Dictionary<string, HashSet<string>> FindEntityClasses(IEnumerable<SceneNode> nodes)
    {
        var classesByGroup = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);

        foreach (var node in nodes)
        {
            if (node is ShapeSceneNode { ToolsMaterial: { } toolsMaterial })
            {
                Add(node, toolsMaterial);
            }
            else if (node is MeshCollectionNode meshes)
            {
                foreach (var mesh in meshes.RenderableMeshes)
                {
                    foreach (var drawCall in mesh.DrawCalls)
                    {
                        Add(node, drawCall.Material);
                    }
                }
            }
        }

        return classesByGroup;

        void Add(SceneNode node, RenderMaterial material)
        {
            if (ToolBrushGroups.GetGroup(material.Material.Name) is not { } group)
            {
                return;
            }

            if (!classesByGroup.TryGetValue(group, out var entityClasses))
            {
                entityClasses = new HashSet<string>(StringComparer.Ordinal);
                classesByGroup.Add(group, entityClasses);
            }

            entityClasses.Add(ToolBrushGroups.GetEntityClass(node));
        }
    }

    private void Show(ImmutableHashSet<string> paths)
    {
        CheckedPaths = paths;
        var hidden = new List<(string Group, string? EntityClass)>();

        foreach (var (path, brushes) in BrushesByPath)
        {
            if (!paths.Contains(path))
            {
                hidden.Add(brushes);
            }
        }

        Tools.HiddenToolBrushGroups = hidden.ToFrozenSet();
    }
}
