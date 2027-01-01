using System.Linq;
using ValveKeyValue;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.Serialization.KeyValues;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Texts of entities, for everything that shows or searches them.</summary>
internal static class EntityText
{
    public static string GetClass(EntityLump.Entity entity) => entity.GetStringProperty("classname", string.Empty);

    public static string GetName(EntityLump.Entity entity) => entity.TargetName ?? string.Empty;

    /// <summary>Finds the entities that a text names, in the same order. Slow in a large map, so call in the background.</summary>
    /// <param name="entities">Entities to search.</param>
    /// <param name="name">Name, which can have a wildcard.</param>
    public static EntityLump.Entity[] FindNamed(IReadOnlyList<EntityLump.Entity> entities, string name)
        => [.. entities.Where(entity => entity.TargetName is { } targetName && EntityLump.EntityNameMatches(name, targetName))];

    /// <summary>Gets the text of a property. A string has no quotes and no mark for a kind of resource, and anything else is KeyValues3 text.</summary>
    public static string GetValue(KVObject value)
        => value.ValueType == KVValueType.String ? (string)value : EntityLump.StringifyValue(value);
}
