using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Part of a row, for several rows whose parts line up like the cells of a table.</summary>
public static class ShareControl
{
    /// <summary>Arranges the content of a part of the row around, which keeps its share whatever the content needs.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="share">Part of the width of the row, from 0 to 1.</param>
    /// <param name="name">Name of the controls, which another part of the row shows. Null for none.</param>
    public static Scope Share(this Ui ui, double share, string? name = null, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var part = ui.OpenContainer(new LayoutStyle { Width = new Sizing(Grows: true, Share: share) }, file, line);

        if (name != null)
        {
            ui.RowName = name;
        }

        return part;
    }
}
