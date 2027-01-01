using System.Threading;
using ValveKeyValue;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.UI.Controls;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Row with a property of another entity that names an entity.</summary>
/// <param name="source">Entity with the property.</param>
/// <param name="property">Name of the property.</param>
/// <param name="value">Text of the property, which can have a wildcard.</param>
internal sealed class EntityReference(EntityLump.Entity source, string property, string value)
{
    public static readonly TableColumn<EntityReference>[] Columns =
    [
        new("Source", static (reference, ref text) => text.AppendLiteral(EntityText.GetName(reference.Source))) { IsLink = true },
        new("Class", static (reference, ref text) => text.AppendLiteral(EntityText.GetClass(reference.Source))),
        new("Property", static (reference, ref text) => text.AppendLiteral(reference.Property)),
        new("Value", static (reference, ref text) => text.AppendLiteral(reference.Value)),
    ];

    public EntityLump.Entity Source { get; } = source;

    private string Property { get; } = property;

    private string Value { get; } = value;

    /// <summary>Finds the properties of other entities that name an entity, in the order of the entities. Slow in a large map, so call in the background.</summary>
    /// <param name="entity">Entity to find. One without a name has no references.</param>
    /// <param name="entities">Entities to search.</param>
    /// <param name="cancellationToken">Token that stops the search.</param>
    public static EntityReference[] FindAll(EntityLump.Entity entity, IReadOnlyList<EntityLump.Entity> entities, CancellationToken cancellationToken)
    {
        var name = EntityText.GetName(entity);

        if (name.Length == 0)
        {
            return [];
        }

        var references = new List<EntityReference>();

        foreach (var source in entities)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (source == entity)
            {
                continue;
            }

            foreach (var (property, value) in source.Properties)
            {
                if (value.ValueType != KVValueType.String || property.Equals("targetname", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var text = EntityText.GetValue(value);

                if (EntityLump.EntityNameMatches(text, name))
                {
                    references.Add(new EntityReference(source, property, text));
                }
            }
        }

        return [.. references];
    }
}
