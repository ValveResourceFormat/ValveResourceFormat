#if DEBUG
using System.Linq;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.App.Shell;

/// <summary>Bars of inner tabs in the <see cref="Gallery"/>.</summary>
internal static class GalleryTabs
{
    private sealed record Item(string Title) : IInnerTabItem;

    private static readonly Item[] Items = [.. new[] { "MODEL", "a&b", "i", "MVTX (11)", "日本語", "AG2 ANIMATION GRAPH (a name that doesn't fit)", "DATA" }.Select(static title => new Item(title))];

    private static Item Selected = Items[0];

    public static void Build(Ui ui)
    {
        Selected = ui.InnerTabBar("Inner tabs", Items, Selected).Selected ?? Selected;

        ui.NextLooks(new ControlLook(ControlState.Normal, HasFocusRing: true));
        Selected = ui.InnerTabBar("Focused inner tabs", Items, Selected).Selected ?? Selected;
    }
}
#endif
