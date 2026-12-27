using System.Drawing;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Menu bar in the title bar, its menus, and context menus.</summary>
public static class MenuControl
{
    // Sizes in pixels at 100% scale

    /// <summary>Width and height of the icons in the bar, which look as large as the marks of the window buttons.</summary>
    private const int BarIconSize = 20;

    /// <summary>Corner radius of the highlight, which keeps the corners inside of the round ones of the menu.</summary>
    private const int RowRadius = 4;

    /// <summary>Background of the items. Has the focus while keys choose an item.</summary>
    private sealed class Bar : Control
    {
        public override bool TakesFocus => true;
    }

    private abstract class Item : PressableControl
    {
        public ItemIcon? Icon { get; set; }

        public ItemText? Text { get; set; }

        public override bool TakesFocus => false;

        public override PointerShape PointerShape => PointerShape.Arrow;
    }

    /// <summary>Item of the bar that acts like a button.</summary>
    private class BarItem : Item
    {
        protected override string? HiddenText => Text!.IsHidden ? Name : base.HiddenText;

        public override void Draw(Painter painter) => DrawFill(painter, Look.State);

        protected void DrawFill(Painter painter, ControlState state)
        {
            var theme = Theme.Current;
            painter.TitleBarFill(Place, state, theme.ControlBoxHighlight, theme.Contrast);
        }
    }

    /// <summary>Item of the bar that opens a menu.</summary>
    private sealed class Title : BarItem
    {
        public bool IsOpen { get; set; }

        public override bool OpensPopup => true;

        /// <summary>An open menu has the focus through its title.</summary>
        public override bool TakesFocus => IsOpen;

        public override bool TakesFocusOnPress => false;

        public override bool OnInput(Ui ui, in InputEvent input)
        {
            if (input.Kind != InputKind.ButtonPressed)
            {
                return false;
            }

            Toggle(ui);
            return true;
        }

        public override void OnClick(in InputEvent input)
        {
            // The press has opened or closed the menu
        }

        public override bool OnAction(Ui ui, ControlAction action, string? value)
        {
            if (action != ControlAction.Press)
            {
                return false;
            }

            Toggle(ui);
            return true;
        }

        private void Toggle(Ui ui)
        {
            if (ui.Layers.Opener == this)
            {
                ui.Layers.Close();
            }
            else
            {
                ui.Layers.Open(new ShownMenu(this, IsByKey: false));
            }
        }

        /// <summary>Draws the title of the open menu again, above the shadow of the menu. The title looks as under the pointer.</summary>
        public void DrawOpen(Painter painter)
        {
            DrawFill(painter, ControlState.Hovered);
            painter.Draw(Icon!);
            painter.Draw(Text!);
        }
    }

    /// <summary>Background of an open menu, and the title of a menu in the bar. The items scroll when the window is too low.</summary>
    private sealed class Popup : ScrollArea
    {
        /// <summary><see cref="Layers.MenuCount"/> of the menu that the popup shows.</summary>
        private int MenuNumber;

        public override bool TakesFocus => false;

        public override Rectangle PointerPlace => Place;

        protected override int TrackRadius => RowRadius;

        /// <summary>Begins at the first item when the menu has just opened. Call in each build.</summary>
        public void Begin(Ui ui)
        {
            Update(ui);

            if (MenuNumber != ui.Layers.MenuCount)
            {
                MenuNumber = ui.Layers.MenuCount;
                Reset();
            }
        }

        public override void Draw(Painter painter)
        {
            var theme = Theme.Current;

            painter.Shadow(Place, Theme.LargeRadius);
            painter.Box(Place, theme.AppMiddle, Theme.LargeRadius);
            painter.Border(Place, theme.Border, radius: Theme.LargeRadius);
            base.Draw(painter);

            if (Parent is Title title)
            {
                title.DrawOpen(painter);
            }
        }
    }

    /// <summary>Row of a menu.</summary>
    private sealed class Row : Item
    {
        private Shortcut? Shortcut;
        private string? Keys;

        /// <summary>Text of the shortcut at the right end, or null for none.</summary>
        public ItemText? KeysText { get; set; }

        public override string? ShortcutText => Keys;

        /// <summary>Formats the shortcut that does the same as the row, or null for none.</summary>
        public void SetShortcut(Shortcut? shortcut)
        {
            if (shortcut != Shortcut)
            {
                Shortcut = shortcut;
                Keys = shortcut?.ToString();
            }
        }

        public override void Draw(Painter painter)
        {
            var theme = Theme.Current;
            var isDisabled = Look.State == ControlState.Disabled;
            var isHighlighted = IsChosenItem && !isDisabled;

            if (isHighlighted)
            {
                painter.Box(Place, theme.HoverAccent, RowRadius);
            }

            if (IsChosenItem)
            {
                painter.Border(Place, theme.Accent, radius: RowRadius);
            }

            Text!.IsSoft = isDisabled;
            KeysText?.IsSoft = !isHighlighted;
        }
    }

    /// <summary>Arranges <see cref="Menu"/> and <see cref="MenuItem"/> from left to right in the title bar. All texts are left out at once when one doesn't fit.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for automation.</param>
    public static Scope MenuBar(this Ui ui, string name, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var bar = ui.Add<Bar>(Role.MenuBar, name, file, line, new LayoutStyle { Arrangement = Arrangement.Row, Height = Sizing.Grow, CollapsesX = true });
        return ui.Enter(bar, file, line);
    }

    /// <summary>Shows an item of the menu bar that opens a menu. The content is built even while the menu is closed, for the shortcuts of the items.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="text">Text of the item, which is also the name of the menu for automation.</param>
    /// <param name="icon">Icon before the text.</param>
    /// <param name="accessKey">Letter in upper case that opens the menu together with Alt, or null.</param>
    public static Scope Menu(this Ui ui, string text, Icon icon, char? accessKey = null, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var title = AddToBar<Title>(ui, text, icon, accessKey, file, line);
        title.IsOpen = ui.Layers.Opener == title;

        if (ui.GetMenu(title) == null)
        {
            return ui.EnterParent(title, file, line);
        }

        return OpenPopup(ui, title, file, line);
    }

    /// <summary>Shows the open context menu. Call only while a control such as <c>ui.TabBar</c> returns the menu.</summary>
    public static Scope ContextMenu(this Ui ui, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var menu = ui.Layers.Menu ?? ui.ChosenMenu;
        return OpenPopup(ui, menu!.Opener, file, line);
    }

    private static Scope OpenPopup(Ui ui, Control opener, string file, int line)
    {
        var style = new LayoutStyle { Arrangement = Arrangement.Form, Padding = new Edges(Theme.ThinSpacing), ScrollsY = true };
        var scope = ui.OpenPopup<Popup>(opener, Role.Menu, style, file, line);

        ((Popup)ui.Parent).Begin(ui);
        return scope;
    }

    /// <summary>Shows an item of a menu, or a button in the menu bar.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="text">Text of the item, which is also the name for automation.</param>
    /// <param name="icon">Icon before the text, or null for none. The menu bar needs one.</param>
    /// <param name="shortcut">Key that does the same wherever the focus is, or null. A context menu only shows the key.</param>
    /// <param name="accessKey">Letter in upper case that chooses the item, or null for the first letter of the text.</param>
    /// <returns>Whether the user chose the item or pressed the key. The menu is closed then, and the focus is back.</returns>
    public static bool MenuItem(this Ui ui, string text, Icon? icon = null, Shortcut? shortcut = null, char? accessKey = null, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var isInContextMenu = ui.Parent is Popup { Parent: not Title };
        var isPressed = !isInContextMenu && shortcut is { } key && ui.Shortcut(key);

        if (ui.Parent is Title)
        {
            return isPressed;
        }

        if (ui.Parent is Bar)
        {
            return AddToBar<BarItem>(ui, text, icon, accessKey, file, line).IsClicked || isPressed;
        }

        return AddToMenu(ui, text, icon, shortcut, accessKey, file, line).IsClicked || isPressed;
    }

    /// <summary>Adds an icon and a text, which is hidden while the bar is too narrow for all texts.</summary>
    private static T AddToBar<T>(Ui ui, string text, Icon? icon, char? accessKey, string file, int line) where T : BarItem, new()
    {
        var item = Add<T>(ui, text, accessKey, file, line, new LayoutStyle
        {
            Arrangement = Arrangement.Row,
            Height = Sizing.Grow,
            Padding = new Edges(Theme.SmallSpacing),
            Gap = Theme.SmallSpacing,
            AlignY = Alignment.Center,
        });

        using (ui.Enter(item, file, line))
        {
            item.Icon = ItemIcon.Add(ui, icon, BarIconSize);
            item.Text = AddText(ui, item, new LayoutStyle { HideOrder = 1 });
        }

        return item;
    }

    /// <summary>Adds a row with icon, text and shortcut. The icon is the label of a form, so the texts of all rows begin at the same place.</summary>
    private static Row AddToMenu(Ui ui, string text, Icon? icon, Shortcut? shortcut, char? accessKey, string file, int line)
    {
        var row = Add<Row>(ui, text, accessKey, file, line, new LayoutStyle
        {
            Arrangement = Arrangement.Row,
            Width = Sizing.Grow,
            Padding = new Edges(Theme.Spacing, Theme.SmallSpacing, Theme.Spacing, Theme.SmallSpacing),
            Gap = Theme.Spacing,
            AlignY = Alignment.Center,
        });

        row.SetShortcut(shortcut);

        using (ui.Enter(row, file, line))
        {
            row.Icon = ItemIcon.Add(ui, icon, Theme.IconSize, new LayoutStyle { IsLabel = true });
            row.Text = AddText(ui, row);
            row.KeysText = null;

            if (row.ShortcutText is { } keys)
            {
                ui.Space();
                row.KeysText = ItemText.Add(ui, keys, TextSize.Small);
            }
        }

        return row;
    }

    private static T Add<T>(Ui ui, string text, char? accessKey, string file, int line, in LayoutStyle style) where T : Item, new()
    {
        var item = ui.Add<T>(Role.MenuItem, text, file, line, style);
        item.AccessKey = accessKey;
        return item;
    }

    /// <summary>Adds the text of an item, with a line below the access key while keys choose the items.</summary>
    private static ItemText AddText(Ui ui, Item item, in LayoutStyle style = default)
    {
        var text = ItemText.Add(ui, item.Name, TextSize.Small, style);
        text.UnderlinedIndex = null;

        if (item.AccessKey is { } letter && ui.Layers.ShowsAccessKey(item))
        {
            text.UnderlinedIndex = FindLetter(item.Name, letter);
        }

        return text;
    }

    /// <summary>Finds a letter in a text, at the start of a word if possible.</summary>
    private static int FindLetter(string text, char letter)
    {
        for (var i = 0; i < text.Length; i++)
        {
            var startsWord = i == 0 || text[i - 1] == ' ';

            if (startsWord && char.ToUpperInvariant(text[i]) == letter)
            {
                return i;
            }
        }

        return text.IndexOf(letter, StringComparison.OrdinalIgnoreCase);
    }
}
