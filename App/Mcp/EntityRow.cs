#if DEBUG
using System.Linq;
using ValveResourceFormat.App.Viewers;
using ValveResourceFormat.ResourceTypes;

namespace ValveResourceFormat.App.Mcp;

/// <summary>Entity with the state at the time of a tool call. Any thread can read this.</summary>
/// <param name="Id">Id from <see cref="EntityTable"/>.</param>
/// <param name="Data">Entity of the map file, which never changes.</param>
/// <param name="SpawnGroup">Name of the other map that the entity came with, or null for the map itself.</param>
/// <param name="IsSky">Whether it belongs to the 3D sky.</param>
/// <param name="Position">Place in the world that the view shows.</param>
/// <param name="IsTrigger">Whether it spawned as a trigger, or has the class of one.</param>
internal sealed record EntityRow(int Id, EntityLump.Entity Data, string? SpawnGroup, bool IsSky, Vector3 Position, bool IsTrigger)
{
    /// <summary>Describes the entity for a reply.</summary>
    /// <param name="fields">Keys of the properties to add, or null for none.</param>
    public object Describe(string[]? fields = null) => new
    {
        Id,
        Classname = EntityText.GetClass(Data),
        Targetname = Data.TargetName,
        SpawnGroup,
        Sky = McpJson.Flag(IsSky),
        Position,
        Fields = fields == null ? null : GetValues(key => fields.Contains(key, StringComparer.OrdinalIgnoreCase)),
    };

    /// <summary>Gets the texts of the properties whose key <paramref name="isWanted"/> accepts.</summary>
    public Dictionary<string, string> GetValues(Func<string, bool> isWanted)
        => Data.Properties.Where(pair => isWanted(pair.Key)).ToDictionary(static pair => pair.Key, static pair => EntityText.GetValue(pair.Value));
}
#endif
