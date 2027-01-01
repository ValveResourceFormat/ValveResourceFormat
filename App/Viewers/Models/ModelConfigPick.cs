using ValveResourceFormat.ResourceTypes.ModelData;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Choice that a config of a model leads to.</summary>
/// <param name="Element">Element of the config, a <see cref="ModelConfigUserPick"/> or a <see cref="ModelConfigRandomPick"/>.</param>
/// <param name="Title">State key of the element with a colon.</param>
/// <param name="Items">Names of the configs to choose from, after "Random" for a random choice.</param>
/// <param name="Chosen">Index in <paramref name="Items"/>.</param>
internal sealed record ModelConfigPick(ModelConfigElement Element, string Title, IReadOnlyList<string> Items, int Chosen);
