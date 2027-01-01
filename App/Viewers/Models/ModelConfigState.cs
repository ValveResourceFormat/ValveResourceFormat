using ValveResourceFormat.ResourceTypes.ModelData;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Chosen config of a model with the choices that it leads to. Created anew each time a config is applied.</summary>
/// <param name="Config">Index in <see cref="ModelConfigs.Names"/>, or -1 for a config that is not listed.</param>
/// <param name="Picks">Choices in the order of the evaluation, one for each state key.</param>
internal sealed record ModelConfigState(int Config, ModelConfigPick[] Picks)
{
    /// <summary>Whether a random choice is left that the user has not set.</summary>
    public bool CanReroll => Array.Exists(Picks, static pick => pick is { Element: ModelConfigRandomPick, Chosen: 0 });
}
