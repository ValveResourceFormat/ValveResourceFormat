using System.Drawing;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Menu bar in the title bar, its menus, and context menus.</summary>
public static class MenuControl
{
    private static readonly LayoutStyle BarItemStyle = new()
    {
        Arrangement = Arrangement.Row,
        Height = Sizing.Grow,
        Padding = new Edges(Theme.SmallSpacing, Theme.ThinSpacing, Theme.SmallSpacing, Theme.ThinSpacing),
        Gap = Theme.SmallSpacing,
        AlignY = Alignment.Center,
    };

    /// <summary>Background of the items. Has the focus while keys choose an item.</summary>
    private sealed class Bar : Control
    {
        public override bool TakesFocus => true;
    }

    /// <summary>Item of the bar that acts like a button.</summary>
    private sealed class BarItem : PressableControl
    {
        public ItemText? Text { get; set; }

        protected override ReadOnlySpan<char> HiddenText => Text!.IsHidden ? Name : base.HiddenText;

        public override bool TakesFocus => false;

        public override void Draw(Painter painter) => DrawBarFill(painter, Place, Look.State);
    }

    /// <summary>Item of the bar that opens a menu with the press.</summary>
    private sealed class Title : Control
    {
        public ItemIcon? Icon { get; set; }

        public ItemText? Text { get; set; }

        public bool IsOpen { get; set; }

        protected override ReadOnlySpan<char> HiddenText => Text!.IsHidden ? Name : base.HiddenText;

        public override bool IsInteractive => true;

        public override bool OpensPopup => true;

        /// <summary>An open menu has the focus through its title.</summary>
        public override bool TakesFocus => IsOpen;

        public override bool TakesFocusAt(Point position) => false;

        /// <summary>Opens or closes the menu.</summary>
        public override bool Press(Ui ui, bool isByKey)
        {
            ui.Layers.Toggle(this, isByKey);
            return true;
        }

        public override void Draw(Painter painter) => DrawBarFill(painter, Place, Look.State);

        /// <summary>Draws the title again, as under the pointer.</summary>
        public override void DrawAboveMenu(Painter painter)
        {
            painter.ReplaceClip(Clip);
            DrawBarFill(painter, Place, ControlState.Hovered);
            painter.Draw(Icon!);
            painter.Draw(Text!);
        }
    }

    /// <summary>Background of an open menu. The items scroll when the window is too low.</summary>
    private sealed class Popup : ScrollArea
    {
        /// <summary><see cref="Layers.MenuCount"/> of the menu that the popup shows.</summary>
        private int MenuNumber;

        /// <summary>Whether the build has added an item since the last separator.</summary>
        public bool HasItem { get; set; }

        /// <summary>Whether a separator shows once another item follows.</summary>
        public bool EndsGroup { get; set; }

        public override bool TakesFocus => false;

        public override Rectangle PointerPlace => Place;

        /// <summary>Begins at the first item when the menu has just opened. Call in each build.</summary>
        public void Begin(Ui ui)
        {
            Update(ui);
            HasItem = false;
            EndsGroup = false;

            if (MenuNumber != ui.Layers.MenuCount)
            {
                MenuNumber = ui.Layers.MenuCount;
                Reset();
            }
        }

        public override void Draw(Painter painter)
        {
            var theme = Theme.Current;

            painter.PopupFrame(Place, theme.AppMiddle, theme.Border, Theme.LargeRadius);
            base.Draw(painter);
        }
    }

    /// <summary>Line between two groups of items.</summary>
    private sealed class Separator : Control
    {
        public static readonly LayoutStyle Style = new() { Width = Sizing.Grow, Height = Sizing.Fixed(Theme.Spacing) };

        public override void Draw(Painter painter)
        {
            var line = Place with { Y = Place.Y + (Place.Height - painter.LineWidth) / 2, Height = painter.LineWidth };
            painter.Box(line, Theme.Current.Border);
        }
    }

    /// <summary>Row of a menu.</summary>
    private sealed class Row : PressableControl
    {
        private Shortcut? Shortcut;
        private string? Keys;

        /// <summary>Text of the shortcut at the right end, or null for none.</summary>
        public ItemText? KeysText { get; set; }

        public override string? ShortcutText => Keys;

        public override bool TakesFocus => false;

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
            var isHighlighted = IsChosenItem && Look.State != ControlState.Disabled;

            if (isHighlighted)
            {
                painter.Box(Place, theme.HoverAccent, Theme.RowRadius);
            }

            if (IsChosenItem)
            {
                painter.Border(Place, theme.Accent, radius: Theme.RowRadius);
            }

            KeysText?.IsSoft = !isHighlighted;
        }
    }

    /// <summary>Fills an item of the bar under the pointer or while pressed.</summary>
    private static void DrawBarFill(Painter painter, Rectangle place, ControlState state)
    {
        var theme = Theme.Current;
        painter.TitleBarFill(place, state, theme.ControlBoxHighlight, theme.Contrast, Theme.FrameRadius);
    }

    /// <summary>Arranges <see cref="Menu"/> and <see cref="MenuItem"/> from left to right in the title bar. All texts are left out at once when one doesn't fit.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for automation.</param>
    public static Scope MenuBar(this Ui ui, string name, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var bar = ui.Add<Bar>(Role.MenuBar, name, file, line, new LayoutStyle
        {
            Arrangement = Arrangement.Row,
            Height = Sizing.Grow,
            Padding = new Edges(Theme.SmallSpacing),
            Gap = Theme.SmallSpacing,
            CollapsesX = true,
        });

        return ui.Enter(bar, file, line);
    }

    /// <summary>Shows an item of the menu bar that opens a menu. The content is built even while the menu is closed, for the shortcuts of the items.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="text">Text of the item, which is also the name of the menu for automation.</param>
    /// <param name="icon">Icon before the text.</param>
    /// <param name="accessKey">Letter in upper case that opens the menu together with Alt, or null.</param>
    public static Scope Menu(this Ui ui, string text, Icon icon, char? accessKey = null, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var title = Add<Title>(ui, text, accessKey, file, line, BarItemStyle);
        title.IsOpen = ui.Layers.Opener == title;

        using (ui.Enter(title, file, line))
        {
            title.Icon = ItemIcon.Add(ui, icon, Theme.TitleBarIconSize);
            title.Text = AddBarText(ui, title);
        }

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
        var style = new LayoutStyle { Arrangement = Arrangement.Form, Padding = new Edges(Theme.SmallSpacing), ScrollsY = true };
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
        var container = FindContainer(ui);
        var isInContextMenu = container is Popup { Parent: not Title };
        var isPressed = !isInContextMenu && shortcut is { } key && ui.Shortcut(key);

        if (container is Title)
        {
            return isPressed;
        }

        if (container is Bar)
        {
            return AddToBar(ui, text, icon, accessKey, file, line).IsClicked || isPressed;
        }

        var popup = (Popup)container!;

        if (popup.EndsGroup)
        {
            ui.Add<Separator>(Role.Separator, string.Empty, file, line, Separator.Style);
            popup.EndsGroup = false;
        }

        popup.HasItem = true;
        return AddToMenu(ui, text, icon, shortcut, accessKey, file, line).IsClicked || isPressed;
    }

    /// <summary>Shows a line between the items before and after. Not without any on one of the sides, and never twice in a row.</summary>
    public static void MenuSeparator(this Ui ui)
    {
        if (FindContainer(ui) is Popup popup)
        {
            popup.EndsGroup = popup.HasItem;
        }
    }

    /// <summary>Finds the menu, the closed title or the bar around the next item.</summary>
    private static Node? FindContainer(Ui ui) => ui.Parent is ItemNode item ? item.Container : ui.Parent;

    /// <summary>Adds a button with icon and text to the menu bar.</summary>
    private static BarItem AddToBar(Ui ui, string text, Icon? icon, char? accessKey, string file, int line)
    {
        var item = Add<BarItem>(ui, text, accessKey, file, line, BarItemStyle);

        using (ui.Enter(item, file, line))
        {
            ItemIcon.Add(ui, icon, Theme.TitleBarIconSize);
            item.Text = AddBarText(ui, item);
        }

        return item;
    }

    /// <summary>Adds a text that is hidden while the bar is too narrow for all texts.</summary>
    private static ItemText AddBarText(Ui ui, Control item) => AddText(ui, item, new LayoutStyle { HideOrder = 1 });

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
            ItemIcon.Add(ui, icon, Theme.IconSize, new LayoutStyle { IsLabel = true });
            AddText(ui, row);
            row.KeysText = null;

            if (row.ShortcutText is { } keys)
            {
                ui.Space();
                row.KeysText = ItemText.Add(ui, keys, TextSize.Small);
            }
        }

        return row;
    }

    private static T Add<T>(Ui ui, string text, char? accessKey, string file, int line, in LayoutStyle style) where T : Control, new()
    {
        var item = ui.Add<T>(Role.MenuItem, text, file, line, style);
        item.AccessKey = accessKey;
        return item;
    }

    /// <summary>Adds the text of an item, with a line below the access key while keys choose the items.</summary>
    private static ItemText AddText(Ui ui, Control item, in LayoutStyle style = default)
    {
        var text = ItemText.Add(ui, item.Name, TextSize.Small, style);
        text.Cut = ItemText.GetCut(item.Name);
        text.UnderlinedIndex = null;

        if (item.AccessKey is { } letter && ui.Layers.ShowsAccessKey(item))
        {
            text.UnderlinedIndex = FindLetter(item.Name, letter);
        }

        return text;
    }

    /// <summary>Finds a letter in a text, at the start of a word if possible.</summary>
    internal static int FindLetter(string text, char letter)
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
