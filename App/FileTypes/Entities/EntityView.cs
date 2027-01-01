using System.Linq;
using System.Threading.Tasks;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Viewers;
using ValveResourceFormat.IO.Fgd;
using ValveResourceFormat.Renderer;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.FileTypes;

/// <summary>List of entities above the filters, and the details of one entity at the right.</summary>
internal sealed class EntityView : View
{
    /// <summary>Names in the order of <see cref="EntityKind"/>.</summary>
    private static readonly string[] KindNames = ["Everything", "Mesh Entities", "Point Entities"];

    private readonly Func<IReadOnlyList<EntityLump.Entity>> GetEntities;
    private readonly Action<EntityLump.Entity>? GoTo;

    /// <summary>Entities in the order of the file, which the rows show once they are filtered.</summary>
    private IReadOnlyList<EntityLump.Entity> Entities = [];

    /// <summary><see cref="Entities"/> that the rows were sorted from.</summary>
    private IReadOnlyList<EntityLump.Entity>? SortedFrom;

    private readonly EntityRows Rows;

    private readonly EntityDetails Details;

    private EntityFilter Filter = new();

    /// <summary>Whether the rows haven't got the last change of <see cref="Filter"/> yet.</summary>
    private bool IsNewFilter = true;

    private Job? RowsJob;
    private Job? IconsJob;

    /// <summary>Classes whose icon was searched for, also those without one.</summary>
    private readonly HashSet<string> SearchedClasses = [];

    /// <summary>Part of the width that the list takes, from 0 to 1.</summary>
    private double ListShare = 0.5;

    /// <inheritdoc cref="EntityRows.DetailedEntity"/>
    public EntityLump.Entity? DetailedEntity => Rows.DetailedEntity;

    /// <param name="tab">Tab that owns the view.</param>
    /// <param name="getEntities">Callback for the entities to list, called in each build. Returns another list after a change.</param>
    /// <param name="goTo">Callback that shows an opened entity in the map, or null without a map.</param>
    public EntityView(Tab tab, Func<IReadOnlyList<EntityLump.Entity>> getEntities, Action<EntityLump.Entity>? goTo = null) : base(tab)
    {
        GetEntities = getEntities;
        GoTo = goTo;
        Rows = new EntityRows(tab.Jobs, ShowDetails);
        Details = new EntityDetails(tab, GetDetailsTitle(null), Rows.SelectLinked);
    }

    public override async Task LoadAsync(Job job)
    {
        Entities = GetEntities();
        await UpdateRowsAsync(job);
        await job.Wait(Rows.Sorted);
        await job.Wait(Details.Shown);
    }

    /// <summary>Filters the entities again, after a change of them or of the filter.</summary>
    private async Task UpdateRowsAsync(Job job)
    {
        var entities = Entities;
        var filter = Filter;
        var hasNewEntities = entities != SortedFrom;
        var sorted = hasNewEntities ? await job.RunLong(() => EntityRows.Sort(entities)) : Rows.Entities;
        var found = await job.RunLong(() => filter.Find(sorted, job.Token));

        Rows.ShowFiltered(sorted, found, IsNewFilter);
        SortedFrom = entities;
        IsNewFilter = false;

        if (hasNewEntities)
        {
            Tab.Jobs.Restart(ref IconsJob, "Load entity icons", LoadIconsAsync);
        }
    }

    private void ShowDetails() => Details.Show(new ObjectDescription(GetDetailsTitle(DetailedEntity), DetailedEntity, Entities));

    /// <summary>Gets the heading of the details. An entity without a name shows its class instead.</summary>
    private static string GetDetailsTitle(EntityLump.Entity? entity)
    {
        var title = "Entity Properties";

        if (entity == null)
        {
            return title;
        }

        var name = EntityText.GetName(entity);

        if (name.Length == 0)
        {
            name = EntityText.GetClass(entity);
        }

        if (name.Length > 0)
        {
            title += $" - {name}";
        }

        if (entity.ParentLump?.Resource?.FileName is { } fileName)
        {
            title += $" - Entity Lump: {fileName}";
        }

        return title;
    }

    /// <summary>Loads the icons of all new classes one after another. Each one shows as soon as it is there.</summary>
    private async Task LoadIconsAsync(Job job)
    {
        var context = Tab.Context!;

        // Keeps the package open, and closes only the files that the icons have opened
        using var iconContext = context.CreateChild();

        try
        {
            var classes = await job.RunLong(() => EntityClassCatalog.Get(context, new GuiLoggerAdapter(nameof(RendererContext))));

            foreach (var name in Rows.Entities.Select(EntityText.GetClass).Except(SearchedClasses))
            {
                if (classes.FindClass(name) is { } entityClass && await job.RunLong(() => EntityIcons.Load(entityClass, iconContext)) is { } icon)
                {
                    Rows.ClassIcons.Add(name, icon);
                }

                SearchedClasses.Add(name);
            }
        }
        catch (Exception e) when (!job.IsCancelled)
        {
            // The other classes keep the icons that every file has
            Log.Error(nameof(EntityView), $"Failed to load entity icons for \"{context.DisplayPath}\": {e}");
        }
    }

    public override void Build(Ui ui)
    {
        var entities = GetEntities();

        if (entities != Entities)
        {
            Entities = entities;
            Tab.Jobs.Restart(ref RowsJob, "Filter entities", UpdateRowsAsync);
        }

        using (ui.Split())
        {
            using (ui.PanelWithShare("Entity List", ref ListShare))
            {
                using (ui.Column(hasSpacing: true))
                {
                    ui.Label("Entity List");
                }

                ui.NextIsMain();

                var result = ui.Table("Entity List", Rows, hasStripes: true);

                if (result.Action != RowAction.None)
                {
                    // Opening a row selects it too
                    Rows.FollowSelection();
                }

                if (result.Action == RowAction.Opened)
                {
                    GoTo?.Invoke(result.Item!);
                }

                using (ui.Bar("Filters", isBelowList: true))
                {
                    if (BuildFilters(ui))
                    {
                        IsNewFilter = true;
                        Tab.Jobs.Restart(ref RowsJob, "Filter entities", UpdateRowsAsync);
                    }
                }
            }

            using (ui.SplitRest())
            {
                Details.Build(ui);
            }
        }
    }

    /// <summary>Builds the filters with a third of the width each, or below each other in a narrow panel.</summary>
    /// <returns>Whether the user has changed one.</returns>
    private bool BuildFilters(Ui ui)
    {
        var isChanged = false;

        using (ui.Row(wraps: true, hasSpacing: true, isTopAligned: true))
        {
            using (ui.Group("Objects To Include"))
            {
                var kind = (int)Filter.Kind;
                isChanged |= ui.RadioButtons("Objects To Include", ref kind, KindNames);
                Filter.Kind = (EntityKind)kind;

                using (ui.Form())
                {
                    isChanged |= BuildField(ui, "Class", ref Filter.Class);
                }
            }

            using (ui.Group("Key / Value"))
            {
                using (ui.Form())
                {
                    isChanged |= BuildField(ui, "Key", ref Filter.Key);
                    isChanged |= BuildField(ui, "Value", ref Filter.Value);
                }

                using (ui.FieldRow())
                {
                    isChanged |= ui.Checkbox("Match whole value", ref Filter.MatchesWholeValue);
                }
            }

            using (ui.Group("Entity I/O"))
            using (ui.Form())
            {
                isChanged |= BuildField(ui, "Output", ref Filter.Output);
                isChanged |= BuildField(ui, "Target", ref Filter.Target);
                isChanged |= BuildField(ui, "Input", ref Filter.Input);
                isChanged |= BuildField(ui, "Param", ref Filter.Parameter);
            }
        }

        return isChanged;
    }

    private static bool BuildField(Ui ui, string name, ref string text)
    {
        using (ui.Item(name))
        using (ui.Row(name))
        {
            return ui.TextField(string.Empty, ref text);
        }
    }
}
