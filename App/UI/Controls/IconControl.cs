using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Shows an icon without a function.</summary>
public static class IconControl
{
    /// <summary>Shows an icon beside a text that says the same. Not listed for automation.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="icon">Icon to show.</param>
    /// <param name="size">Width and height in pixels at 100% scale.</param>
    public static void Icon(this Ui ui, Icon icon, int size, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        => ItemIcon.Add(ui, icon, size, default, file, line);
}
