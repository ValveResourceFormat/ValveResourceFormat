#if DEBUG
using System.Runtime.CompilerServices;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Controls;

namespace ValveResourceFormat.App.Shell;

/// <summary>List of the pages in the <see cref="GalleryView"/>. The selected one shows.</summary>
internal sealed class GalleryPages : TreeRows<GalleryPage>
{
    /// <summary>Pages in the order of the list.</summary>
    public IReadOnlyList<GalleryPage> All { get; }

    public GalleryPage Shown => SelectedItem!;

    public GalleryPages(Tab tab)
    {
        All =
        [
            new GalleryButtons(tab),
            new GalleryTextFields(tab),
            new GalleryNumbers(tab),
            new GalleryChoices(tab),
            new GallerySidebarRows(tab),
            new GalleryLists(tab),
            new GalleryTables(tab),
            new GalleryGrids(tab),
            new GalleryTrees(tab),
            new GalleryTexts(tab),
            new GalleryMenus(tab),
            new GalleryTasks(tab),
            new GalleryLayout(tab),
            new GalleryWindow(tab),
            new GalleryColors(tab),
            new GallerySound(tab),
            new GalleryViewer(tab),
        ];

        SetRoot(All[0]);

        for (var i = 1; i < All.Count; i++)
        {
            AddRoot(All[i], isFirst: false);
        }
    }

    /// <summary>Selects the page with a title, and scrolls to its row.</summary>
    public void Show(string title)
    {
        foreach (var page in All)
        {
            if (page.Title == title)
            {
                Reveal([page]);
                return;
            }
        }

        throw new ArgumentException($"The gallery has no page with the title {title}", nameof(title));
    }

    protected override bool HasChildren(GalleryPage item) => false;

    protected override ReadOnlySpan<GalleryPage> GetChildren(GalleryPage item) => [];

    protected override void AppendItemText(GalleryPage item, ref DefaultInterpolatedStringHandler text) => text.AppendLiteral(item.Title);
}
#endif
