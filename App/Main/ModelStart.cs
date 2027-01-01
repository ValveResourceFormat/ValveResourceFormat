namespace ValveResourceFormat.App.Main;

/// <summary>State of a model in the view that its file was opened from.</summary>
/// <param name="MeshGroups">Names of the active mesh groups.</param>
/// <param name="Skin">Name of the material group, or null for the first one.</param>
/// <param name="Animation">Full name of the animation, or null for the bind pose.</param>
internal sealed record ModelStart(IReadOnlyList<string> MeshGroups, string? Skin, string? Animation);
