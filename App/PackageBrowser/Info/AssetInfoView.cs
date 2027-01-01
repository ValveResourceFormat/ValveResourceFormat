using System.IO;
using System.Threading.Tasks;
using ValvePak;
using ValveResourceFormat.App.Configuration;
using ValveResourceFormat.App.Files;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Base;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.PackageBrowser;

/// <summary>Facts about a file above the assets that refer to it, and the data of the asset at the right. Without an asset only the facts.</summary>
/// <param name="tab">Tab that owns the view.</param>
/// <param name="context">Context of the package, which can close earlier than the view.</param>
/// <param name="info">Content of the view.</param>
internal sealed class AssetInfoView(Tab tab, VrfGuiContext context, SingleAssetInfo info) : View(tab)
{
    /// <summary>Part of the width that the left half takes, from 0 to 1.</summary>
    private double LeftShare = 0.5;

    /// <summary>Part of the height that the facts take, from 0 to 1.</summary>
    private double FactsShare = 0.5;

    /// <summary>Opens a tab behind all others with the asset info of a file. The tab doesn't keep the package open.</summary>
    /// <param name="packageTab">Tab of the package.</param>
    /// <param name="file">File in the package.</param>
    public static void Open(Tab packageTab, PackageEntry file)
    {
        var app = packageTab.App;
        var context = packageTab.Context!;

        app.ActiveTabs.AddLast(new Tab(app, CreateLabel(file.GetFullPath()), (tab, job) => LoadAsync(tab, job, context, file))
        {
            OpenedFrom = packageTab,
        });
    }

    private static TabLabel CreateLabel(string path) => new(Path.GetFileName(path), path, AppIcons.Icons["Info"]);

    private static async Task<View> LoadAsync(Tab tab, Job job, VrfGuiContext context, PackageEntry file)
    {
        var assetInfo = await job.Wait(context.LoadToolsAssetInfoAsync(tab.App.Jobs));
        var info = await job.RunLong(() => new SingleAssetInfo(context.FileName, file, assetInfo, job.Token));
        tab.SetLabel(CreateLabel(info.AssetPath));
        return new AssetInfoView(tab, context, info);
    }

    public override void Build(Ui ui)
    {
        if (!info.HasAsset)
        {
            BuildFacts(ui);
            return;
        }

        using (ui.Split())
        {
            using (ui.PanelWithShare("File", ref LeftShare))
            using (ui.Split(panelSide: PanelSide.Top))
            {
                using (ui.PanelWithShare("Facts", ref FactsShare))
                {
                    BuildFacts(ui);
                }

                using (ui.SplitRest())
                {
                    BuildReferences(ui, info.References);
                }
            }

            using (ui.SplitRest())
            {
                ui.TextViewer("Asset info", info.Data, Settings.Config.TextViewerFontSize);
            }
        }
    }

    private void BuildFacts(Ui ui)
    {
        ui.NextIsMain();
        ui.TextViewer("Facts", info.Facts, Settings.Config.TextViewerFontSize);
    }

    private void BuildReferences(Ui ui, ReferenceTree references)
    {
        var result = ui.Tree("References", references, isSoft: true);

        if (result is { Action: RowAction.Opened, Item: { } file })
        {
            OpenReference(file.Text);
        }
    }

    private void OpenReference(string path) => Tab.Jobs.Start("Open file", async job =>
    {
        // Packages must not close between the search and the new tab
        using var hold = await KeepPackagesOpenAsync(job);
        await Tab.App.OpenReferenceAsync(path, context, Tab, job);
    });

    /// <summary>Waits for contexts that close, and creates a child of the innermost open one.</summary>
    /// <returns>Null when all are closed. Then a search finds only loose files.</returns>
    private async Task<VrfGuiContext?> KeepPackagesOpenAsync(Job job)
    {
        for (var open = context; open != null; open = open.ParentGuiContext)
        {
            if (!open.IsClosed)
            {
                return new VrfGuiContext(open.FileName, open);
            }

            // A search would still find entries of the package that closes
            await job.Wait(open.DisposalCompleted);
        }

        return null;
    }
}
