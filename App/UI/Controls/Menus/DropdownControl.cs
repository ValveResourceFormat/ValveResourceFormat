using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Box with the chosen one of several items, which opens a list of all items.</summary>
public static class DropdownControl
{
    /// <summary>Width of the text in a flat dropdown in em, whichever item shows.</summary>
    private const int FlatWidth = 4;

    private static readonly LayoutStyle BoxStyle = new()
    {
        Arrangement = Arrangement.Row,
        Width = Sizing.Grow,
        Padding = Theme.FramePadding,
        Gap = Theme.SmallSpacing,
        AlignY = Alignment.Center,
    };

    private static readonly LayoutStyle FlatStyle = BoxStyle with { Width = new Sizing(Grows: false, FitsContent: true) };

    /// <summary>Shows a dropdown, which takes a share of the free width. Disabled without items.</summary>
    /// <remarks>A closed one in a toolbar shows the name while the first item is chosen, which stands for no choice.</remarks>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for the tooltip and automation. Empty in a row or column that has a name.</param>
    /// <param name="selected">Index of the chosen item, or -1 for none. Replaced after each choice of the user.</param>
    /// <param name="items">Texts of the items. Another list after each change.</param>
    /// <param name="headers">Indices of the items that are headers of the items below and can't be chosen, or null for none.</param>
    /// <param name="cutsStart">Whether an item that is too wide for the box loses the start. For items with different ends.</param>
    /// <param name="isFlat">Whether the frame shows only under the pointer, as for the buttons of a <see cref="ToolRowControl.ToolRow"/>. For short items, whose width the dropdown keeps.</param>
    /// <returns>Whether the user chose another item.</returns>
    public static bool Dropdown(this Ui ui, string name, ref int selected, IReadOnlyList<string> items, IReadOnlySet<int>? headers = null, bool cutsStart = false, bool isFlat = false, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        using (ui.Disable(items.Count == 0))
        {
            var box = ui.Add<DropdownBox>(Role.Dropdown, name, file, line, isFlat ? FlatStyle : BoxStyle);
            box.IsFlat = isFlat;
            var isChanged = box.IsChanged;

            if (isChanged)
            {
                selected = box.Rows.Selected;
            }

            box.Update(ui, items, headers, selected);

            using (ui.Enter(box, file, line))
            {
                var shownText = box.ShownText ?? string.Empty;
                var text = ItemText.Add(ui, shownText, TextSize.Normal, new LayoutStyle { Width = Sizing.Grow });
                text.Cut = cutsStart ? TextCut.Start : ItemText.GetCut(shownText);

                // As wide as a field, whichever item shows
                text.FixedWidth = isFlat ? FlatWidth : Theme.FieldWidth;
                text.IsNeverCut = isFlat;
                ItemArrow.Add(ui, pointsDown: true, file, line);
            }

            if (ui.Layers.Opener == box)
            {
                using (ui.OpenPopup<DropdownList>(box, Role.ListBox, DropdownList.GetPopupStyle(ui), file, line))
                {
                    box.List = (DropdownList)ui.Parent;
                    box.List.UpdateRows(ui);
                }
            }

            return isChanged;
        }
    }

    /// <inheritdoc cref="Dropdown(Ui, string, ref int, IReadOnlyList{string}, IReadOnlySet{int}, bool, bool, string, int)"/>
    public static void Dropdown(this Ui ui, string name, IValue<int> selected, IReadOnlyList<string> items, IReadOnlySet<int>? headers = null, bool cutsStart = false, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var index = selected.Value;

        if (ui.Dropdown(name, ref index, items, headers, cutsStart, isFlat: false, file, line))
        {
            selected.Set(index);
        }
    }
}
