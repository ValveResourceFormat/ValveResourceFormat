using System.Collections.Immutable;
using System.Linq;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.Renderer.Editor;
using ValveResourceFormat.UI.Controls;

namespace ValveResourceFormat.App.Viewers;

/// <summary>
/// Layers of a viewer that the user shows and hides, in all of its scenes.
/// All methods apart from <see cref="Check"/> are for the viewer thread.
/// </summary>
internal sealed class SceneLayers
{
    private readonly Renderer.Renderer Renderer;
    private readonly ToolsVisibility Tools;

    /// <summary>Layers of <see cref="Items"/>. Any other layer always shows.</summary>
    private IReadOnlyCollection<WorldLayer> ListedLayers = [];

    /// <summary>Listed layers that showed after the last <see cref="Apply"/>. The logic of a map can have changed them since.</summary>
    private readonly HashSet<WorldLayer> ShownLayers = [];

    /// <summary>Scenes that got the hidden layers already. The logic of a map can load more.</summary>
    private readonly HashSet<Scene> KnownScenes = [];

    /// <summary>Checked paths on the viewer thread, published as <see cref="Checked"/>.</summary>
    private ImmutableHashSet<string> CheckedPaths = [];

    /// <summary>Layers of the scene as a tree, in the order of their first nodes. Set at the end of the load.</summary>
    public CheckItems Items { get; private set; } = new([]);

    /// <summary>Paths of the checked <see cref="Items"/>. Change them with <see cref="Check"/>.</summary>
    public ViewerValue<ImmutableHashSet<string>> Checked { get; }

    /// <summary>Whether to show content that the game hides, such as triggers and clips.</summary>
    public ViewerValue<bool> ShowTools { get; }

    /// <summary>
    /// Whether <see cref="WorldLayer.DisabledEntities"/> shows whenever <see cref="WorldLayer.Entities"/> does,
    /// because the game decides which disabled entities show. Counts from the next <see cref="Apply"/>.
    /// </summary>
    public bool ShowsDisabledWithEntities { get; set; }

    /// <param name="values">Values of the viewer.</param>
    /// <param name="renderer">Renderer with the scenes.</param>
    /// <param name="tools">Filter for tools materials, which also decides about layers that the game doesn't show.</param>
    public SceneLayers(ViewerValues values, Renderer.Renderer renderer, ToolsVisibility tools)
    {
        Renderer = renderer;
        Tools = tools;
        Checked = values.Add(() => CheckedPaths);
        ShowTools = values.Add(() => Tools.ShowTools, SetShowTools);
    }

    /// <summary>Lists the layers that the user can hide, and shows those that <paramref name="isShown"/> accepts. Call at the end of the load.</summary>
    /// <param name="layers">Layers to list. Names that differ only in case share an item, which is checked when one of the layers shows.</param>
    /// <param name="isShown">Callback that returns whether a layer shows at the start.</param>
    public void List(IReadOnlyCollection<WorldLayer> layers, Func<WorldLayer, bool> isShown)
    {
        var shownNames = layers.Where(isShown).Select(static layer => layer.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

        ListedLayers = layers;
        Items = new CheckItems(layers.Select(static layer => layer.Name), shownNames.Contains, out CheckedPaths);
        Apply(appliesAll: true);
    }

    /// <summary>Checks or unchecks a layer with everything below. UI thread only.</summary>
    public void Check(string path, bool isChecked)
    {
        var checkedPaths = Items.Check(Checked.Value, path, isChecked);

        Checked.Set(checkedPaths, () =>
        {
            CheckedPaths = Items.Check(CheckedPaths, path, isChecked);
            Apply(appliesAll: false);
        });
    }

    /// <summary>
    /// Checks the listed layers of hidden nodes with everything below, and turns on <see cref="ShowTools"/> when a node needs it.
    /// What the user has hidden in another way stays hidden.
    /// </summary>
    public void Reveal(IReadOnlyCollection<SceneNode> nodes)
    {
        // Before ShowTools changes, because layers that only it hides get checked too
        WorldLayer[] layers = [.. nodes.Where(static node => !node.LayerEnabled).SelectMany(static node => node.Layers).Distinct().Where(ListedLayers.Contains)];

        if (nodes.Any(static node => node.Layers.Any(static layer => layer.IsToolsOnly)))
        {
            Tools.ShowTools = true;
        }

        foreach (var layer in layers)
        {
            CheckedPaths = Items.Check(CheckedPaths, layer.Name, isChecked: true);
        }

        // The logic of a map can have hidden a layer whose item stayed checked
        ShownLayers.ExceptWith(layers);
        Apply(appliesAll: false);
    }

    private void SetShowTools(bool showsTools)
    {
        Tools.ShowTools = showsTools;
        Apply(appliesAll: false);
    }

    /// <summary>Whether the check boxes and <see cref="ShowTools"/> let a listed layer show.</summary>
    private bool IsShown(WorldLayer layer)
    {
        if (layer == WorldLayer.DisabledEntities && ShowsDisabledWithEntities)
        {
            layer = WorldLayer.Entities;
        }

        return CheckedPaths.Contains(layer.Name) && Tools.IsLayerShown(layer);
    }

    /// <summary>Shows and hides the listed layers in all scenes.</summary>
    /// <param name="appliesAll">Whether to set all layers, which undoes changes by the logic of a map. Otherwise only those that the user has changed since the last call.</param>
    public void Apply(bool appliesAll)
    {
        List<WorldLayer> layersToShow = [];
        List<WorldLayer> layersToHide = [];

        foreach (var layer in ListedLayers)
        {
            var isShown = IsShown(layer);
            var hasChanged = isShown ? ShownLayers.Add(layer) : ShownLayers.Remove(layer);

            if (!hasChanged && !appliesAll)
            {
                continue;
            }

            var changedLayers = isShown ? layersToShow : layersToHide;
            changedLayers.Add(layer);
        }

        foreach (var scene in Renderer.Scenes)
        {
            scene.SetLayersEnabled(layersToShow, true);
            scene.SetLayersEnabled(layersToHide, false);

            if (appliesAll)
            {
                KnownScenes.Add(scene);
            }
        }
    }

    /// <summary>Hides layers in the scenes of maps that the logic has loaded since the last call. Call before each frame.</summary>
    public void HideInNewScenes()
    {
        var scenes = Renderer.Scenes;

        for (var i = 0; i < scenes.Count; i++)
        {
            if (KnownScenes.Add(scenes[i]))
            {
                // Shows none, because the logic can already have hidden some
                scenes[i].SetLayersEnabled(ListedLayers.Where(layer => !ShownLayers.Contains(layer)), false);
            }
        }

        if (KnownScenes.Count > scenes.Count)
        {
            KnownScenes.IntersectWith(scenes);
        }
    }
}
