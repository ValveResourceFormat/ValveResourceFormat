using ValveResourceFormat.ResourceTypes;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Entity or part of a map for <see cref="EntityDetails"/>. Nothing in here changes afterwards.</summary>
/// <param name="Title">Heading of the details.</param>
/// <param name="Entity">Entity to show, or null for none.</param>
/// <param name="Entities">Entities to search for inputs and references.</param>
/// <param name="ReadMapRows">Callback for the rows behind the properties of the entity, or null for none. Runs in the background.</param>
internal sealed record ObjectDescription(
    string Title,
    EntityLump.Entity? Entity,
    IReadOnlyList<EntityLump.Entity> Entities,
    Func<List<EntityProperty>>? ReadMapRows = null);
