using System.Linq;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Viewers;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.App.FileTypes;

/// <summary>Entities as the rows of a table with their class and name.</summary>
/// <param name="jobs">Owner of the sorting.</param>
/// <param name="showDetails">Callback that shows the details of <see cref="DetailedEntity"/>, after another choice and after a filter.</param>
internal sealed class EntityRows(JobOwner jobs, Action showDetails) : TableRows<EntityLump.Entity>(jobs, Columns, sortedBy: Columns[0])
{
    private static readonly TableColumn<EntityLump.Entity>[] Columns =
    [
        new("Class", static (entity, ref text) => text.AppendLiteral(EntityText.GetClass(entity)))
        {
            Comparison = static (first, second) => string.Compare(EntityText.GetClass(first), EntityText.GetClass(second), StringComparison.OrdinalIgnoreCase),
        },
        new("Name", static (entity, ref text) => text.AppendLiteral(EntityText.GetName(entity)))
        {
            Comparison = static (first, second) => string.Compare(EntityText.GetName(first), EntityText.GetName(second), StringComparison.OrdinalIgnoreCase),
        },
    ];

    /// <summary>All entities, also those that a filter hides, by class and then by name.</summary>
    public EntityLump.Entity[] Entities { get; private set; } = [];

    /// <summary>Icons that the game has for a class. The other classes get theirs from the properties of the entity.</summary>
    public Dictionary<string, Icon> ClassIcons { get; } = [];

    /// <summary>Entity for the details, or null without rows. The topmost selected one, or the first one when a filter leaves none selected.</summary>
    public EntityLump.Entity? DetailedEntity { get; private set; }

    public override string? EmptyText => Entities.Length > 0 ? "No results" : null;

    /// <summary>Sorts entities by class and then by name. Can be called on any thread.</summary>
    public static EntityLump.Entity[] Sort(IEnumerable<EntityLump.Entity> entities)
        => [.. entities.OrderBy(EntityText.GetClass, StringComparer.OrdinalIgnoreCase).ThenBy(EntityText.GetName, StringComparer.OrdinalIgnoreCase)];

    /// <summary>Shows all entities.</summary>
    /// <param name="entities">Result of <see cref="Sort"/>.</param>
    public void ShowAll(EntityLump.Entity[] entities)
    {
        Entities = entities;
        Show(entities);
    }

    /// <summary>Updates <see cref="DetailedEntity"/> after the user has selected other rows. Stays the same when none is selected.</summary>
    public void FollowSelection()
    {
        var entity = FirstSelectedItem ?? DetailedEntity;

        if (entity != DetailedEntity)
        {
            DetailedEntity = entity;
            showDetails();
        }
    }

    protected override void OnRowsChanged(bool hasNewItems)
    {
        if (!hasNewItems)
        {
            FollowSelection();
            return;
        }

        DetailedEntity = FirstSelectedItem ?? FirstItem;
        showDetails();
    }

    protected override Icon GetItemIcon(EntityLump.Entity item)
    {
        if (ClassIcons.TryGetValue(EntityText.GetClass(item), out var icon))
        {
            return icon;
        }

        if (item.ContainsKey("model"))
        {
            return AppIcons.ForExtension("mdl");
        }

        return AppIcons.ForExtension(item.ContainsKey("effect_name") ? "pcf" : "ents");
    }
}
