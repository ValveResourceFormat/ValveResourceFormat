using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Area that scrolls content that is too high.</summary>
public static class ScrollControl
{
    /// <summary>
    /// Shares the free space with other areas and arranges the content from top to bottom.
    /// Content that is too high scrolls with the wheel, the scrollbar, and the keys that no control inside uses.
    /// </summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for automation.</param>
    public static Scope Scroll(this Ui ui, string name, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var area = ui.Add<ScrollArea>(Role.ScrollArea, name, file, line, new LayoutStyle { Width = Sizing.Grow, Height = Sizing.Grow, ScrollsY = true });
        area.Update(ui);
        return ui.Enter(area, file, line);
    }
}
