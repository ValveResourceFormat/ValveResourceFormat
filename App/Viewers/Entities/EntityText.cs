using ValveKeyValue;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.Serialization.KeyValues;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Texts of entities, for everything that shows or searches them.</summary>
internal static class EntityText
{
    public static string GetClass(EntityLump.Entity entity) => entity.GetStringProperty("classname", string.Empty);

    public static string GetName(EntityLump.Entity entity) => entity.TargetName ?? string.Empty;

    /// <summary>Gets the text of a property. A string has no quotes and no mark for a kind of resource, and anything else is KeyValues3 text.</summary>
    public static string GetValue(KVObject value)
        => value.ValueType == KVValueType.String ? (string)value : EntityLump.StringifyValue(value);
}
