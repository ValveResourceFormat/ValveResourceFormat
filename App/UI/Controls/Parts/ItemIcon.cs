using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Icon inside of another control, such as a menu item or a tab.</summary>
internal sealed class ItemIcon : Control
{
    /// <summary>Picture to show, or null for none.</summary>
    public Icon? Icon { get; set; }

    /// <summary>Adds an icon to the current control.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="icon">Icon, or null to take only the height of one.</param>
    /// <param name="size">Width and height at 100% scale.</param>
    /// <param name="style">Layout options without a size.</param>
    public static ItemIcon Add(Ui ui, Icon? icon, int size, in LayoutStyle style = default, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var width = icon == null ? 0 : size;
        var item = ui.Add<ItemIcon>(Role.Icon, string.Empty, file, line, style with { Width = Sizing.Fixed(width), Height = Sizing.Fixed(size) });
        item.Icon = icon;
        return item;
    }

    public override void Draw(Painter painter)
    {
        if (Icon != null)
        {
            // The first picture of a menu, dialog or new tab has to show all icons
            painter.Icon(Place, Icon, isUrgent: IsInPopup || Dialog != null || Parent is TabButton, isDisabled: !IsEnabled);
        }
    }
}
