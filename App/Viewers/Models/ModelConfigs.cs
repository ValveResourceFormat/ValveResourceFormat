using ValveResourceFormat.Renderer;
using ValveResourceFormat.Renderer.SceneNodes;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.ResourceTypes.ModelData;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Configs of a model, which attach other models and choose a skin, a color and body groups. Viewer thread only.</summary>
/// <param name="scene">Scene that gets the attached models.</param>
/// <param name="model">Model with the configs.</param>
/// <param name="node">Node of the model.</param>
internal sealed class ModelConfigs(Scene scene, Model model, ModelSceneNode node)
{
    /// <summary>Applies the config that entities with the model start with. Its random choices are drawn anew each time.</summary>
    /// <returns>Whether the model has this config.</returns>
    public bool ApplySpawnConfig()
    {
        if (model.Configs.Evaluate(ModelConfigList.SpawnConfigName, state: null, Random.Shared) is not { } config)
        {
            return false;
        }

        foreach (var attached in node.ApplyConfig(config, Vector3.One))
        {
            scene.Add(attached, dynamic: true);
        }

        return true;
    }
}
