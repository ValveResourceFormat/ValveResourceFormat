using System.Diagnostics;
using System.Linq;
using ValveKeyValue;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.Renderer.SceneNodes;
using ValveResourceFormat.ResourceTypes.ModelData;

namespace ValveResourceFormat.App.Viewers;

/// <summary>
/// Configs of a model, which attach other models and choose a skin, a color and body groups.
/// The UI thread calls <see cref="ChooseConfig"/>, <see cref="Choose"/> and <see cref="Reroll"/>, and the viewer thread all other methods.
/// </summary>
internal sealed class ModelConfigs
{
    private const string NoConfig = "(none)";

    /// <summary>Node of the model, set by <see cref="Load"/>.</summary>
    private ModelSceneNode? Node;

    /// <summary>Name of the applied config, or null for none.</summary>
    private string? ConfigName;

    /// <summary>Result of the applied config, or null for none.</summary>
    private ModelConfigResult? Result;

    /// <summary>Models that <see cref="Result"/> attaches.</summary>
    private readonly List<ModelSceneNode> AttachedNodes = [];

    /// <summary>Choices of the user by state key. User picks have the name of a config, and random picks an index.</summary>
    private readonly Dictionary<string, KVObject> Picked = [];

    /// <summary>Indices that random picks drew while the user had not set them, by state key.</summary>
    private readonly Dictionary<string, int> Drawn = [];

    /// <summary>State after the last <see cref="Apply"/>, published as <see cref="State"/>.</summary>
    private ModelConfigState AppliedState = new(-1, []);

    /// <summary>Names of the configs to choose from, with "(none)" at the end. Empty for a model without configs. Set by the load.</summary>
    public string[] Names { get; private set; } = [];

    public ViewerValue<ModelConfigState> State { get; }

    /// <param name="values">Values of the viewer.</param>
    public ModelConfigs(ViewerValues values)
    {
        State = values.Add(() => AppliedState);
    }

    /// <summary>Lists the configs of a model, and applies the one that entities with the model start with.</summary>
    /// <param name="node">Node of the model. Its scene gets the attached models.</param>
    /// <returns>Whether the model has this config.</returns>
    public bool Load(ModelSceneNode node)
    {
        var configs = node.Model.Configs;

        if (configs.Configs.Count == 0)
        {
            return false;
        }

        Node = node;

        var names = configs.Configs
            .Where(static config => config.IsTopLevel)
            .OrderBy(static config => config.Name != ModelConfigList.SpawnConfigName)
            .Select(static config => config.Name);
        Names = [.. names, NoConfig];

        ConfigName = configs.Find(ModelConfigList.SpawnConfigName)?.Name;
        Apply();

        return ConfigName != null;
    }

    /// <summary>Applies another config. Random choices stay as they were drawn.</summary>
    /// <param name="index">Index in <see cref="Names"/>.</param>
    public void ChooseConfig(int index)
    {
        State.Set(State.Value with { Config = index }, () =>
        {
            ConfigName = index == Names.Length - 1 ? null : Names[index];
            Apply();
        });
    }

    /// <summary>Applies the config with another choice. The first item of a random choice gives back what was drawn.</summary>
    /// <param name="pick">Choice in <see cref="ModelConfigState.Picks"/>.</param>
    /// <param name="index">Index in <see cref="ModelConfigPick.Items"/>.</param>
    public void Choose(ModelConfigPick pick, int index)
    {
        var state = State.Value;
        var picks = Array.ConvertAll(state.Picks, other => other == pick ? pick with { Chosen = index } : other);

        State.Set(state with { Picks = picks }, () =>
        {
            SetPicked(pick, index);
            Apply();
        });
    }

    /// <summary>Draws all random choices again that the user has not set.</summary>
    public void Reroll()
    {
        // The state stays until the draw, and tools wait for the new one
        State.Set(State.Value, () =>
        {
            Drawn.Clear();
            Apply();
        });
    }

    private void SetPicked(ModelConfigPick pick, int index)
    {
        var key = pick.Element.StateKey;

        if (pick.Element is not ModelConfigRandomPick)
        {
            Picked[key] = pick.Items[index];
        }
        else if (index > 0)
        {
            Picked[key] = index - 1;
        }
        else
        {
            Picked.Remove(key);
        }
    }

    /// <summary>Replaces what the last config has attached and set by that of the chosen one.</summary>
    private void Apply()
    {
        Debug.Assert(Node != null);

        RemoveAttachedNodes();
        RestoreAppearance(Node);

        Result = ConfigName == null ? null : Node.Model.Configs.Evaluate(ConfigName, CreateState(), Random.Shared);

        if (Result != null)
        {
            KeepDrawn(Result);
        }

        // Before the models load, so that the controls name this config also after an error
        AppliedState = CreateAppliedState();

        if (Result == null)
        {
            return;
        }

        AttachedNodes.AddRange(Node.ApplyConfig(Result, Vector3.One));

        foreach (var attached in AttachedNodes)
        {
            Node.Scene.Add(attached, dynamic: true);
        }
    }

    private void RemoveAttachedNodes()
    {
        foreach (var attached in AttachedNodes)
        {
            attached.Scene.Remove(attached, dynamic: true);
            attached.Delete();
        }

        AttachedNodes.Clear();
    }

    /// <summary>Sets what the last config has set back to the defaults of the model. What the user has set beside it stays.</summary>
    private void RestoreAppearance(ModelSceneNode node)
    {
        node.Tint = Vector3.One;

        if (Result == null)
        {
            return;
        }

        if (Result.MaterialGroup != null && node.GetMaterialGroups().FirstOrDefault() is { } defaultSkin)
        {
            node.SetMaterialGroup(defaultSkin);
        }

        foreach (var choice in node.GetBodyGroupChoices())
        {
            if (node.Model.MeshGroups.Defaults.Contains(choice.MeshGroup) && Result.BodyGroups.Keys.Contains(choice.BodyGroup, StringComparer.OrdinalIgnoreCase))
            {
                node.SetBodyGroupChoice(choice);
            }
        }
    }

    /// <summary>Creates the "config_state" with everything that was drawn and picked.</summary>
    private KVObject CreateState()
    {
        var state = new KVObject();

        foreach (var (key, index) in Drawn)
        {
            state[key] = index;
        }

        foreach (var (key, choice) in Picked)
        {
            state[key] = choice;
        }

        return state;
    }

    private void KeepDrawn(ModelConfigResult result)
    {
        foreach (var (element, index) in result.Picks)
        {
            if (element is ModelConfigRandomPick && !Picked.ContainsKey(element.StateKey))
            {
                Drawn[element.StateKey] = index;
            }
        }
    }

    private ModelConfigState CreateAppliedState()
    {
        // Choices with the same key share their value
        var picks = (Result?.Picks ?? [])
            .DistinctBy(static pick => pick.Pick.StateKey)
            .Select(pick => CreatePick(pick.Pick, pick.Choice))
            .ToArray();

        return new ModelConfigState(Array.IndexOf(Names, ConfigName ?? NoConfig), picks);
    }

    /// <param name="element">Element of the config.</param>
    /// <param name="choice">Index of the config that was drawn or picked.</param>
    private ModelConfigPick CreatePick(ModelConfigElement element, int choice)
    {
        var title = $"{element.StateKey}:";

        if (element is not ModelConfigRandomPick randomPick)
        {
            return new ModelConfigPick(element, title, ((ModelConfigUserPick)element).Choices, choice);
        }

        var choices = randomPick.Choices;
        var chosen = Picked.ContainsKey(element.StateKey) ? choice + 1 : 0;

        return new ModelConfigPick(element, title, [$"Random ({choices[choice]})", .. choices], chosen);
    }
}
