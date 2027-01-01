using ValveResourceFormat.ResourceTypes;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Data of a map from the files, which stays the same while the map plays.</summary>
/// <param name="Name">Folder of the map without the package, such as <c>maps/de_dust2</c>.</param>
/// <param name="World">World of the map.</param>
/// <param name="FirstNode">First world node that was loaded, or null for a map without one.</param>
internal sealed record LoadedMap(string Name, World World, WorldNode? FirstNode);
