using System.Threading.Tasks;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Viewers;

/// <summary>Panel with the properties, connections and references of one entity, in a tab each. Can also show a part of a map, which has only properties.</summary>
internal sealed class EntityDetails
{
    /// <summary>Tab with a table, whose page keeps the widths of the columns while the tab is hidden.</summary>
    /// <param name="Title">Text of the tab.</param>
    /// <param name="Page">Page with the table.</param>
    private sealed record DetailsTab(string Title, Page Page) : IInnerTabItem;

    private readonly JobOwner Jobs;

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

    /// <summary>Whether anything can be seen since the start or the last <see cref="Clear"/>.</summary>
    public bool HasContent { get; private set; }

    /// <summary>Task that ends when the entity of the last <see cref="Show"/> can be seen.</summary>
    public Task Shown => FillJob?.Ended ?? Task.CompletedTask;

    /// <param name="jobs">Owner of the background work, such as the tab.</param>
    /// <param name="emptyTitle">Heading before the first <see cref="Show"/>.</param>
    /// <param name="onClosed">Callback for the close button and Escape, or null for details that always show.</param>
    public EntityDetails(JobOwner jobs, string emptyTitle, Action? onClosed = null)
    {
        Jobs = jobs;
        OnClosed = onClosed;
        Content = new EntityDetailsContent(emptyTitle, jobs);
        Page = new Page(BuildContent, jobs: jobs);

        Properties = CreateTab("Properties", () => Content.Properties);
        Outputs = CreateTab("Outputs", () => Content.Outputs);
        Inputs = CreateTab("Inputs", () => Content.Inputs);
        References = CreateTab("References", () => Content.References);

        Selected = Properties;
        ShownTabs.Add(Properties);
    }

    private DetailsTab CreateTab<T>(string title, Func<TableRows<T>> getRows) where T : notnull
    {
        return new DetailsTab(title, new Page(Build, jobs: Jobs));

        void Build(Ui ui)
        {
            ui.NextIsMain();
            ui.Table(title, getRows(), isCode: true);
        }
    }

    /// <summary>Shows an entity from the top of the first tab, also the same one again. The old content stays until everything is found.</summary>
    public void Show(ObjectDescription description) => Jobs.Restart(ref FillJob, "Find entity details", job => ShowAsync(description, job));

    private async Task ShowAsync(ObjectDescription description, Job job)
    {
        var content = new EntityDetailsContent(description.Title, Jobs);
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
