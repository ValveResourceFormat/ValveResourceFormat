using System.Threading;
using System.Threading.Tasks;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.Blocks;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.FileTypes;

/// <summary>Table of the blocks that a file has of one type, and the content of the selected one beside it.</summary>
internal sealed class RepeatedBlocksView : View
{
    private readonly BlockItem[] Blocks;

    private readonly Func<Block, CancellationToken, ViewerContent> GetContent;

    private readonly TableRows<BlockItem> Rows;

    /// <summary>Page around <see cref="Content"/>. Keeps the focus beside the table when new content replaces the focused one.</summary>
    private readonly Page ContentPage;

    /// <summary>Row that was selected last, whose content shows or loads.</summary>
    private BlockItem SelectedBlock;

    /// <summary>Row of <see cref="Content"/>.</summary>
    private BlockItem? ShownBlock;

    /// <summary>Content or error of <see cref="ShownBlock"/>. Null before <see cref="LoadAsync"/>.</summary>
    private TabContent Content = null!;

    /// <summary>Job that loads <see cref="SelectedBlock"/>, or null.</summary>
    private Job? Loading;

    /// <summary>Width of the table in pixels at 100% scale.</summary>
    private float TableWidth = 320;

    /// <param name="tab">Tab that owns the view.</param>
    /// <param name="blocks">Rows in the order of the file, at least one.</param>
    /// <param name="getContent">Function that prepares the content of a block on a separate thread.</param>
    public RepeatedBlocksView(Tab tab, BlockItem[] blocks, Func<Block, CancellationToken, ViewerContent> getContent) : base(tab)
    {
        Blocks = blocks;
        GetContent = getContent;
        Rows = new TableRows<BlockItem>(tab.Jobs, BlockItem.Columns, selectsSeveral: false);
        ContentPage = new Page(BuildContent, jobs: tab.Jobs);
        SelectedBlock = blocks[0];
    }

    public override async Task LoadAsync(Job job)
    {
        Rows.Show(Blocks);
        await job.Wait(Rows.Sorted);
        Rows.Select(SelectedBlock);
        await LoadBlockAsync(SelectedBlock, job);
    }

    public override void Build(Ui ui)
    {
        using (ui.Split())
        {
            using (ui.Panel("Blocks", ref TableWidth))
            {
                ui.NextIsMain();
                var result = ui.Table("Blocks", Rows);

                // The last block stays when no row is selected
                if (result.Action != RowAction.None && Rows.SelectedItem is { } item && item != SelectedBlock)
                {
                    Show(item);
                }
            }

            using (ui.SplitRest())
            {
                ui.BuildPage(ContentPage);
            }
        }
    }

    private void BuildContent(Ui ui)
    {
        using (ui.Stack())
        {
            ui.NextIsMain();
            ui.BuildPage(Content.Page);
            ui.LoadingBar(Loading);
        }
    }

    private void Show(BlockItem item)
    {
        SelectedBlock = item;
        Loading?.Cancel();
        Loading = null;

        // The user can come back to the shown block before another one has loaded
        if (item != ShownBlock)
        {
            Loading = Tab.Jobs.Start("Show block", job => LoadBlockAsync(item, job));
        }
    }

    /// <summary>Loads a block, and then shows the content or the error in place of the last block.</summary>
    private async Task LoadBlockAsync(BlockItem item, Job job)
    {
        var content = new TabContent(Tab, $"{item.Block.Type} block {item.Index}", _ => ViewerContent.OpenAsync(Tab, job, token => GetContent(item.Block, token)));
        await content.LoadInside(job);
        Content = content;
        ShownBlock = item;
    }
}
