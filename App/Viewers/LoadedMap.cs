using ValveResourceFormat.ResourceTypes;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Data of a map from the files, which stays the same while the map plays.</summary>
/// <param name="World">World of the map.</param>
/// <param name="FirstNode">First world node that was loaded, or null for a map without one.</param>
/// <param name="Entities">Entities of all lumps, templates and maps that share the scene of the map.</param>
internal sealed record LoadedMap(World World, WorldNode? FirstNode, IReadOnlyList<EntityLump.Entity> Entities);
