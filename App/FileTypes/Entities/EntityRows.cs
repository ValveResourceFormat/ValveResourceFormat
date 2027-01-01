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
/// <param name="showDetails">Callback that shows the details of <see cref="DetailedEntity"/>, after another choice, a filter and a link.</param>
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

    /// <summary>Whether the details show the first row once the rows are sorted, unless a row is selected.</summary>
    private bool ShowsFirst;

    /// <summary>Icons that the game has for a class. The other classes get theirs from the properties of the entity.</summary>
    public Dictionary<string, Icon> ClassIcons { get; } = [];

    /// <summary>
    /// Entity for the details, or null without rows. The topmost selected one, or the first one when a filter leaves none selected.
    /// A link can lead to an entity that the filter hides.
    /// </summary>
    public EntityLump.Entity? DetailedEntity { get; private set; }

    public override string? EmptyText => Entities.Length > 0 ? "No results" : null;

    /// <summary>Sorts entities by class and then by name. Can be called on any thread.</summary>
    public static EntityLump.Entity[] Sort(IEnumerable<EntityLump.Entity> entities)
        => [.. entities.OrderBy(EntityText.GetClass, StringComparer.OrdinalIgnoreCase).ThenBy(EntityText.GetName, StringComparer.OrdinalIgnoreCase)];

    /// <summary>Shows the entities that a filter has found. The selected ones stay selected.</summary>
    /// <param name="entities">All entities, from <see cref="Sort"/>.</param>
    /// <param name="found">Entities for the rows, in the same order.</param>
    /// <param name="isNewFilter">Whether the filter has changed, which scrolls to the start and shows other details.</param>
    public void ShowFiltered(EntityLump.Entity[] entities, EntityLump.Entity[] found, bool isNewFilter)
    {
        Entities = entities;
        ShowsFirst |= isNewFilter;
        var scrolling = isNewFilter ? RowScrolling.ToStart : RowScrolling.None;
        Set(found, scrolling);
    }

    /// <summary>Selects the entities of a link and shows the details of the topmost one. Shows the first entity when a filter hides all.</summary>
    public void SelectLinked(IReadOnlyList<EntityLump.Entity> entities)
    {
        Select(entities);
        DetailedEntity = FirstSelectedItem ?? entities[0];
        showDetails();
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
        if (!hasNewItems || !ShowsFirst)
        {
            FollowSelection();
            return;
        }

        ShowsFirst = false;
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
