using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.Renderer.SceneNodes;
using ValveResourceFormat.ResourceTypes.ModelData;
using ValveResourceFormat.UI.Controls;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Level of detail, body groups, mesh groups and skin of a model. All methods are for the viewer thread.</summary>
internal sealed class ModelParts
{
    private readonly ViewerValues Values;

    /// <summary>Node of the model, set by <see cref="Load"/>.</summary>
    private ModelSceneNode? Node;

    /// <summary>Index in <see cref="Levels"/>, published as <see cref="Level"/>.</summary>
    private int LevelIndex;

    /// <summary>Names of <see cref="MeshGroups"/>.</summary>
    private string[] MeshGroupNames = [];

    /// <summary>Active groups of the node that <see cref="ActiveMeshGroupNames"/> was made from.</summary>
    private ICollection<string>? LastActiveMeshGroups;

    /// <summary>Names of the active <see cref="MeshGroups"/>, published as <see cref="ActiveMeshGroups"/>.</summary>
    private ImmutableHashSet<string> ActiveMeshGroupNames = [];

    /// <summary>"Auto" and the levels of detail, or empty for a model without different ones. Set by the load.</summary>
    public IReadOnlyList<string> Levels { get; private set; } = [];

    /// <summary>Index of the chosen item in <see cref="Levels"/>. The nearest level is drawn for an empty one at an end.</summary>
    public ViewerValue<int> Level { get; }

    /// <summary>Body groups with more than one choice, set by the load.</summary>
    public ModelBodyGroup[] BodyGroups { get; private set; } = [];

    /// <summary>Mesh groups that are in none of the <see cref="BodyGroups"/>, or empty for a single one. Set by the load.</summary>
    public CheckItems MeshGroups { get; private set; } = new([]);

    public ViewerValue<ImmutableHashSet<string>> ActiveMeshGroups { get; }

    /// <summary>Names of the material groups, or empty for a single one. Set by the load.</summary>
    public string[] Skins { get; private set; } = [];

    /// <summary>Index of the active one of the <see cref="Skins"/>.</summary>
    public ViewerValue<int> Skin { get; }

    /// <param name="values">Values of the viewer.</param>
    public ModelParts(ViewerValues values)
    {
        Values = values;
        Level = values.Add(() => LevelIndex, SetLevel);
        ActiveMeshGroups = values.Add(GetActiveMeshGroups, SetActiveMeshGroups);
        Skin = values.Add(GetSkin, index => Node!.SetMaterialGroup(Skins[index]));
    }

    /// <summary>Lists the parts of a model. Call after the config and the state from another view are applied.</summary>
    public void Load(ModelSceneNode node)
    {
        Node = node;
        var model = node.Model;

        if (model.LodInfo.HasDistinctLevels)
        {
            Levels = CreateLevels(model.LodInfo);
        }

        var bodyGroups = model.MeshGroups.BodyGroups.Where(static group => group.Choices.Count > 1).ToArray();
        BodyGroups = Array.ConvertAll(bodyGroups, AddBodyGroup);

        var bodyGroupChoices = bodyGroups.SelectMany(static group => group.Choices).Select(static choice => choice.FullName);
        var meshGroupNames = node.GetMeshGroups().Except(bodyGroupChoices).ToArray();

        if (meshGroupNames.Length > 1)
        {
            MeshGroupNames = meshGroupNames;
            MeshGroups = new CheckItems(meshGroupNames);
        }

        var skins = node.GetMaterialGroups().ToArray();

        if (skins.Length > 1)
        {
            Skins = skins;
        }
    }

    /// <summary>Creates the items of <see cref="Levels"/> with the numbers of <see cref="ModelLodInfo.GetMetricRange"/>.</summary>
    private static string[] CreateLevels(ModelLodInfo levels)
    {
        var texts = new string[levels.LevelCount + 1];
        texts[0] = "Auto";

        for (var level = 0; level < levels.LevelCount; level++)
        {
            texts[level + 1] = FormatLevel(levels, level);
        }

        return texts;
    }

    /// <summary>Formats a level with its range, such as "LOD 2 (10-15)", "LOD 4 (20+)" or "LOD 0 (Empty)".</summary>
    private static string FormatLevel(ModelLodInfo levels, int level)
    {
        if (!levels.AvailableLevels.Contains(level))
        {
            return $"LOD {level} (Empty)";
        }

        if (levels.SwitchDistances.Count <= 1 || level >= levels.SwitchDistances.Count)
        {
            return $"LOD {level}";
        }

        var (min, max) = levels.GetMetricRange(level);

        return max is { } end
            ? string.Create(CultureInfo.InvariantCulture, $"LOD {level} ({min:0.#}-{end:0.#})")
            : string.Create(CultureInfo.InvariantCulture, $"LOD {level} ({min:0.#}+)");
    }

    private void SetLevel(int index)
    {
        LevelIndex = index;
        int? level = index == 0 ? null : index - 1;
        Node!.SetOverrideLod(level);
    }

    private ModelBodyGroup AddBodyGroup(BodyGroup group)
    {
        // A file can have several active choices
        if (GetChoice(group) is var active and >= 0)
        {
            SetChoice(group, active);
        }

        var choices = new string[group.Choices.Count];

        for (var i = 0; i < choices.Length; i++)
        {
            var name = group.Choices[i].Name;
            choices[i] = name.Length == 0 ? $"Model {i}" : name;
        }

        return new ModelBodyGroup($"{group.Name}:", choices, Values.Add(() => GetChoice(group), index => SetChoice(group, index)));
    }

    /// <summary>Gets the index of the first active choice, or -1 for none.</summary>
    private int GetChoice(BodyGroup group)
    {
        var activeGroups = Node!.GetActiveMeshGroups();

        for (var i = 0; i < group.Choices.Count; i++)
        {
            if (activeGroups.Contains(group.Choices[i].FullName))
            {
                return i;
            }
        }

        return -1;
    }

    private void SetChoice(BodyGroup group, int index)
    {
        var otherGroups = Node!.GetActiveMeshGroups().Except(group.Choices.Select(static choice => choice.FullName));
        Node.SetActiveMeshGroups([.. otherGroups, group.Choices[index].FullName]);
    }

    /// <summary>Gets the names of the active mesh groups, as the same set until the node changes.</summary>
    private ImmutableHashSet<string> GetActiveMeshGroups()
    {
        var activeGroups = Node?.GetActiveMeshGroups();

        // The node creates a new collection for each change
        if (activeGroups != null && activeGroups != LastActiveMeshGroups)
        {
            LastActiveMeshGroups = activeGroups;
            ActiveMeshGroupNames = [.. MeshGroupNames.Where(activeGroups.Contains)];
        }

        return ActiveMeshGroupNames;
    }

    private void SetActiveMeshGroups(ImmutableHashSet<string> names)
    {
        var otherGroups = Node!.GetActiveMeshGroups().Except(MeshGroupNames);
        Node.SetActiveMeshGroups([.. otherGroups, .. names]);
    }

    private int GetSkin()
    {
        // The node has no active group until one is chosen, and draws the first one
        return Math.Max(0, Array.IndexOf(Skins, Node?.ActiveMaterialGroup));
    }
}
