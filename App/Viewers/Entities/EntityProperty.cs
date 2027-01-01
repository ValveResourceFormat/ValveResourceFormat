using ValveKeyValue;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.UI.Controls;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Row with a property of an entity. A class, because the rows of a table must never be equal.</summary>
/// <param name="name">Name of the property.</param>
/// <param name="value">Whole text of the value, which can have line breaks.</param>
/// <param name="link">Target of the value.</param>
internal sealed class EntityProperty(string name, string value, PropertyLink link = PropertyLink.None)
{
    public static readonly TableColumn<EntityProperty>[] Columns =
    [
        new("Name", static (property, ref text) => text.AppendLiteral(property.Name)) { UsualText = "lightmapstaticshadows" },
        new("Value", static (property, ref text) => text.AppendLiteral(property.Value)) { IsLink = true },
    ];

    private string Name { get; } = name;

    public string Value { get; } = value;

    public PropertyLink Link { get; } = link;

    /// <summary>Reads all properties in the order of the file. Creates the texts of all values, so call in the background.</summary>
    public static EntityProperty[] ReadAll(EntityLump.Entity entity)
    {
        var properties = new List<EntityProperty>();

        foreach (var (name, value) in entity.Properties)
        {
            var link = value.ValueType == KVValueType.String ? PropertyLink.EntitiesOrFile : PropertyLink.None;
            properties.Add(new EntityProperty(name, EntityText.GetValue(value), link));
        }

        return [.. properties];
    }
}
