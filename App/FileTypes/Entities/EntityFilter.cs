using System.Threading;
using ValveResourceFormat.App.Viewers;
using ValveResourceFormat.ResourceTypes;

namespace ValveResourceFormat.App.FileTypes;

/// <summary>Values that limit the entities in a list. An empty text limits nothing. A copy is independent, so that a job can read it.</summary>
internal record struct EntityFilter()
{
    public EntityKind Kind;

    /// <summary>Part of the class.</summary>
    public string Class = string.Empty;

    /// <summary>Part of the name of a property.</summary>
    public string Key = string.Empty;

    /// <summary>Part of <see cref="EntityText.GetValue"/>, of the same property that matches <see cref="Key"/>.</summary>
    public string Value = string.Empty;

    /// <summary>Whether <see cref="Value"/> is the whole text, in the same case.</summary>
    public bool MatchesWholeValue;

    /// <summary>Part of the name of an output. The same connection has to match the target, input and parameter too.</summary>
    public string Output = string.Empty;

    /// <summary>Part of the target of a connection, which can have a wildcard.</summary>
    public string Target = string.Empty;

    /// <summary>Part of the name of the input that a connection fires.</summary>
    public string Input = string.Empty;

    /// <summary>Part of the parameter of a connection.</summary>
    public string Parameter = string.Empty;

    private readonly bool HasConnectionFilter => Output.Length > 0 || Target.Length > 0 || Input.Length > 0 || Parameter.Length > 0;

    /// <summary>Finds the entities that match everything, in the same order. Slow for a value, so call in the background.</summary>
    /// <param name="entities">Entities to search.</param>
    /// <param name="cancellationToken">Token that stops the search.</param>
    public readonly EntityLump.Entity[] Find(EntityLump.Entity[] entities, CancellationToken cancellationToken)
    {
        var found = new List<EntityLump.Entity>();

        foreach (var entity in entities)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (IsMatch(entity))
            {
                found.Add(entity);
            }
        }

        return [.. found];
    }

    private readonly bool IsMatch(EntityLump.Entity entity)
    {
        var hasKind = Kind switch
        {
            EntityKind.Mesh => entity.ContainsKey("model"),
            EntityKind.Point => !entity.ContainsKey("model"),
            _ => true,
        };

        return hasKind
            && Contains(EntityText.GetClass(entity), Class)
            && HasProperty(entity)
            && HasConnection(entity);
    }

    private readonly bool HasProperty(EntityLump.Entity entity)
    {
        if (Key.Length == 0 && Value.Length == 0)
        {
            return true;
        }

        foreach (var (key, value) in entity.Properties)
        {
            if (Contains(key, Key) && (Value.Length == 0 || IsValue(EntityText.GetValue(value))))
            {
                return true;
            }
        }

        return false;
    }

    private readonly bool IsValue(string text) => MatchesWholeValue ? text == Value : Contains(text, Value);

    private readonly bool HasConnection(EntityLump.Entity entity)
    {
        if (!HasConnectionFilter)
        {
            return true;
        }

        foreach (var connection in entity.Connections ?? [])
        {
            if (Contains(connection.OutputName, Output)
                && Contains(connection.TargetName, Target)
                && Contains(connection.InputName, Input)
                && Contains(connection.OverrideParam, Parameter))
            {
                return true;
            }
        }

        return false;
    }

    private static bool Contains(string text, string part) => part.Length == 0 || text.Contains(part, StringComparison.OrdinalIgnoreCase);
}
