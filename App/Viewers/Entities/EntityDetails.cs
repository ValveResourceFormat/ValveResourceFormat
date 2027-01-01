using System.Threading.Tasks;
using ValveResourceFormat.App.Drawing;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.ResourceTypes;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Viewers;

/// <summary>
/// Panel with the properties, connections and references of one entity, in a tab each. Can also show a part of a map, which has only properties.
/// Names of entities and files are links. In a map, a button fires each connection.
/// </summary>
internal sealed class EntityDetails
{
    /// <summary>Tab with a table, whose page keeps the widths of the columns while the tab is hidden.</summary>
    /// <param name="Title">Text of the tab.</param>
    /// <param name="Page">Page with the table.</param>
    private sealed record DetailsTab(string Title, Page Page) : IInnerTabItem;

    private readonly Tab Tab;
    private readonly Action<IReadOnlyList<EntityLump.Entity>> ShowEntities;
    private readonly MapSimulation? Simulation;
    private readonly Action? OnClosed;

    /// <summary>Page with the title, the tabs and the tables. When the table with the focus goes away, the focus moves to the main control of the page.</summary>
    private readonly Page Page;

    private readonly DetailsTab Properties;
    private readonly DetailsTab Outputs;
    private readonly DetailsTab Inputs;
    private readonly DetailsTab References;

    /// <summary>Tabs that have rows, and always <see cref="Properties"/>.</summary>
    private readonly List<DetailsTab> ShownTabs = [];

    private DetailsTab Selected;

    private EntityDetailsContent Content;

    private Job? FillJob;
    private Job? LinkJob;

    /// <summary>Whether anything can be seen since the start or the last <see cref="Clear"/>.</summary>
    public bool HasContent { get; private set; }

    /// <summary>Task that ends when the entity of the last <see cref="Show"/> can be seen.</summary>
    public Task Shown => FillJob?.Ended ?? Task.CompletedTask;

    /// <param name="tab">Tab with the details, whose context finds the files of links.</param>
    /// <param name="emptyTitle">Heading before the first <see cref="Show"/>.</param>
    /// <param name="showEntities">Callback for a link to one or more entities.</param>
    /// <param name="simulation">Logic of the map that fires connections, or null for no buttons.</param>
    /// <param name="onClosed">Callback for the close button and Escape, or null for details that always show.</param>
    public EntityDetails(Tab tab, string emptyTitle, Action<IReadOnlyList<EntityLump.Entity>> showEntities, MapSimulation? simulation = null, Action? onClosed = null)
    {
        Tab = tab;
        ShowEntities = showEntities;
        Simulation = simulation;
        OnClosed = onClosed;
        Content = CreateContent(emptyTitle);
        Page = new Page(BuildContent, jobs: tab.Jobs);

        Properties = CreateTab("Properties", () => Content.Properties, OpenProperty);
        Outputs = CreateTab("Outputs", () => Content.Outputs, ShowTargets);
        Inputs = CreateTab("Inputs", () => Content.Inputs, connection => ShowEntity(connection.SourceEntity));
        References = CreateTab("References", () => Content.References, reference => ShowEntity(reference.Source));

        Selected = Properties;
        ShownTabs.Add(Properties);
    }

    private EntityDetailsContent CreateContent(string title) => new(title, Tab.Jobs, firesConnections: Simulation != null);

    private DetailsTab CreateTab<T>(string title, Func<TableRows<T>> getRows, Action<T> openLink) where T : notnull
    {
        return new DetailsTab(title, new Page(Build, jobs: Tab.Jobs));

        void Build(Ui ui)
        {
            ui.NextIsMain();
            var disabledReason = Simulation?.State == SimulationState.Stopped ? "The world is not playing." : null;
            var result = ui.Table(title, getRows(), isCode: true, buttonsDisabledReason: disabledReason);

            if (result.Action == RowAction.Opened)
            {
                openLink(result.Item!);
            }
            else if (result.Action == RowAction.Pressed && result.Item is EntityLump.Connection connection)
            {
                Simulation!.Fire(connection);
            }
        }
    }

    private void OpenProperty(EntityProperty property)
    {
        if (property.Link != PropertyLink.None && property.Value.Length > 0)
        {
            Tab.Jobs.Restart(ref LinkJob, "Follow link", job => OpenPropertyAsync(property, job));
        }
    }

    private async Task OpenPropertyAsync(EntityProperty property, Job job)
    {
        if (property.Link == PropertyLink.EntitiesOrFile && await ShowNamedAsync(property.Value, job))
        {
            return;
        }

        Log.Debug(nameof(EntityDetails), $"Opening {property.Value} from external refs");
        await Tab.App.OpenNamedFileAsync(property.Value, Tab.Context!, Tab, job);
    }

    private void ShowTargets(EntityLump.Connection connection)
    {
        if (connection.TargetName.Length > 0)
        {
            Tab.Jobs.Restart(ref LinkJob, "Follow link", job => ShowNamedAsync(connection.TargetName, job));
        }
    }

    /// <summary>Goes to all entities that a name matches.</summary>
    /// <returns>Whether there is any.</returns>
    private async Task<bool> ShowNamedAsync(string name, Job job)
    {
        var entities = Content.Entities;
        var found = await job.Run(() => EntityText.FindNamed(entities, name));

        if (found.Length == 0)
        {
            return false;
        }

        ShowEntities(found);
        return true;
    }

    private void ShowEntity(EntityLump.Entity entity)
    {
        LinkJob?.Cancel();
        ShowEntities([entity]);
    }

    /// <summary>Shows an entity from the top of the first tab, also the same one again. The old content stays until everything is found.</summary>
    public void Show(ObjectDescription description) => Tab.Jobs.Restart(ref FillJob, "Find entity details", job => ShowAsync(description, job));

    private async Task ShowAsync(ObjectDescription description, Job job)
    {
        var content = CreateContent(description.Title);
        await content.LoadAsync(description, job);

        HasContent = true;
        Content = content;
        Selected = Properties;

        ShownTabs.Clear();
        ShownTabs.Add(Properties);
        AddTab(Outputs, content.Outputs.ItemCount);
        AddTab(Inputs, content.Inputs.ItemCount);
        AddTab(References, content.References.ItemCount);
    }

    /// <summary>Forgets that there is content, and cancels the work for the next one.</summary>
    public void Clear()
    {
        FillJob?.Cancel();
        HasContent = false;
    }

    /// <summary>Moves the focus into the table, once the details show.</summary>
    public void FocusTable() => Page.FocusMain();

    private void AddTab(DetailsTab tab, int rowCount)
    {
        if (rowCount > 0)
        {
            ShownTabs.Add(tab);
        }
    }

    public void Build(Ui ui) => ui.BuildPage(Page);

    private void BuildContent(Ui ui)
    {
        BuildTitle(ui);

        var result = ui.InnerTabBar("Entity details", ShownTabs, Selected);

        if (result.Selected != null)
        {
            Selected = result.Selected;
            Selected.Page.OnSelected(movesFocus: !result.IsByKey);
        }

        ui.NextIsMain();
        ui.BuildPage(Selected.Page);
    }

    private void BuildTitle(Ui ui)
    {
        if (OnClosed == null)
        {
            using (ui.Column(hasSpacing: true))
            {
                ui.Label(Content.Title);
            }

            return;
        }

        var isClosed = ui.PanelHeading("Entity details", Content.Title);

        if (ui.Shortcut(new(Key.Escape)) || isClosed)
        {
            OnClosed();
        }
    }
}
