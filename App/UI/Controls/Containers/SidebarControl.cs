using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Column of a sidebar.</summary>
public static class SidebarControl
{
    /// <summary>Arranges groups and controls from top to bottom. Buttons and check boxes that are not in a row are as wide as the sidebar.</summary>
    public static Scope Sidebar(this Ui ui, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var column = ui.Column(hasSpacing: true, file: file, line: line);
        ui.FillsWidth = true;
        return column;
    }
}
