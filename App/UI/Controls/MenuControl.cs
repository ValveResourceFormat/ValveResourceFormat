using System.Drawing;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Menu bar in the title bar, its menus, and context menus.</summary>
public static class MenuControl
{
    // Sizes in pixels at 100% scale
    private const int BarIconSize = 20;
    private const int BarIconSpace = 4;
    private const int BarTextSpaceLeft = 2;
    private const int BarTextSpaceRight = 5;
    private const int IconSize = 24;
    private const int RowHeight = 30;
    private const int RowIconLeft = 3;
    private const int RowTextLeft = 42;
    private const int RowHeightWithoutIcon = 22;
    private const int RowTextLeftWithoutIcon = 33;
    private const int RowSpaceRight = 29;
    private const int ShortcutSpaceLeft = 15;
    private const int ShortcutSpaceRight = 8;

    /// <summary>Corner radius of the highlight, which keeps the corners inside of the round ones of the menu.</summary>
    private const int RowRadius = 4;

    /// <summary>Space around the rows of a menu, including the line at the edge.</summary>
    private const int MenuPadding = 2;

    /// <summary>Background of the items. Has the focus while keys choose an item.</summary>
    private sealed class Bar : Control
    {
        public override bool TakesFocus => true;

        public override void Draw(Painter painter) => painter.TitleBar = painter.TitleBar with { MenuBar = Place, IsMenuBarFocused = IsFocused };
    }

    private abstract class Item : PressableControl
    {
        public Icon? Icon { get; set; }

        public ShapedText? Text { get; set; }

        /// <summary>Font size in pixels per em.</summary>
        public int FontSize { get; set; }

        public Scale Scale { get; set; }

        /// <summary>Whether the <see cref="Control.AccessKey"/> is underlined.</summary>
        public bool ShowsAccessKey { get; set; }

        public override bool TakesFocus => false;

        public override PointerShape PointerShape => PointerShape.Arrow;

        /// <summary>Gets the width of a text in pixels.</summary>
        protected int GetWidth(ShapedText text) => text.Measure(FontSize, int.MaxValue).Width;

        /// <summary>Draws the icon, centered vertically. The distance from the left edge and the size are at 100% scale.</summary>
        protected void DrawIcon(Painter painter, int left, int size)
        {
            var pixels = Scale.ToPixels(size);
            painter.Icon(new Rectangle(Place.X + Scale.ToPixels(left), Place.Y + (Place.Height - pixels) / 2, pixels, pixels), Icon!);
        }

        /// <summary>Draws a text, centered vertically. The left edge is in pixels of the window.</summary>
        protected void DrawText(Painter painter, ShapedText text, int left, Color color)
        {
            painter.UncutText(GetTextOrigin(text, left), text, FontSize, color);
        }

        private Point GetTextOrigin(ShapedText text, int left)
            => new(left, Place.Y + (Place.Height - text.Font.GetLineHeight(FontSize)) / 2);

        /// <summary>Draws <see cref="Text"/> with the access key, centered vertically. The left edge is in pixels of the window.</summary>
        protected void DrawText(Painter painter, int left, Color color)
        {
            DrawText(painter, Text!, left, color);

            if (ShowsAccessKey && AccessKey is { } letter)
            {
                painter.Underline(GetTextOrigin(Text!, left), Text!, FontSize, FindLetter(Name, letter), color);
            }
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

    /// <summary>Item of the bar that acts like a button. Shows only the icon at the smallest width.</summary>
    private class BarItem : Item
    {
        /// <summary>Distance between the left edge and the text in pixels.</summary>
        private int TextLeft => Scale.ToPixels(BarIconSpace) + Scale.ToPixels(BarIconSize) + Scale.ToPixels(BarTextSpaceLeft);

        /// <summary>Width with the text in pixels.</summary>
        private int FullWidth => TextLeft + GetWidth(Text!) + Scale.ToPixels(BarTextSpaceRight);

        public override Measurement Measure(int width)
        {
            var smallestWidth = Scale.ToPixels(BarIconSpace * 2 + BarIconSize);
            return new Measurement(FullWidth, Scale.ToFramePixels(Theme.TitleBarButtonHeight), smallestWidth);
        }

        public override void Draw(Painter painter) => Draw(painter, Look.State);

        protected void Draw(Painter painter, ControlState state)
        {
            var theme = Theme.Current;

            painter.TitleBarFill(Place, state, theme.ControlBoxHighlight, theme.Contrast);
            DrawIcon(painter, BarIconSpace, BarIconSize);

            if (Place.Width >= FullWidth)
            {
                DrawText(painter, Place.X + TextLeft, theme.Contrast);
            }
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

        public override void Draw(Painter painter)
        {
            // The popup draws an open title, above the shadow
            if (!IsOpen)
            {
                base.Draw(painter);
            }
        }

        /// <summary>Draws the title of the open menu, which looks as under the pointer.</summary>
        public void DrawOpen(Painter painter) => Draw(painter, ControlState.Hovered);
    }

    /// <summary>Background of an open menu, and the title of a menu in the bar.</summary>
    private sealed class Popup : Control
    {
        public override bool TakesFocus => false;

        public override PointerShape PointerShape => PointerShape.Arrow;

        public override void Draw(Painter painter)
        {
            var theme = Theme.Current;

            painter.TitleBar = painter.TitleBar with { OpenMenu = Place };
            painter.Shadow(Place, Theme.MenuRadius);
            painter.Box(Place, theme.AppMiddle, Theme.MenuRadius);
            painter.Border(Place, theme.Border, radius: Theme.MenuRadius);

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
        private ShapedText? KeysText;

        /// <summary>Distance between the left edge and the text in pixels.</summary>
        private int TextLeft => Icon == null ? Scale.ToPixels(RowTextLeftWithoutIcon) : Scale.ToPixels(RowTextLeft);

        public override string? ShortcutText => Keys;

        /// <summary>Sets the shortcut that shows at the right end, or null for none.</summary>
        public void SetShortcut(Ui ui, Shortcut? shortcut)
        {
            if (shortcut != Shortcut)
            {
                Shortcut = shortcut;
                Keys = shortcut?.ToString();
            }

            KeysText = Keys == null ? null : ui.Fonts.Shape(Keys);
        }

        public override Measurement Measure(int width)
        {
            var rowWidth = TextLeft + GetWidth(Text!);

            if (KeysText == null)
            {
                rowWidth += Scale.ToPixels(RowSpaceRight);
            }
            else
            {
                rowWidth += Scale.ToPixels(ShortcutSpaceLeft) + GetWidth(KeysText) + Scale.ToPixels(ShortcutSpaceRight);
            }

            return new Measurement(rowWidth, 0, SmallestWidth: rowWidth);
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

            if (Icon != null)
            {
                DrawIcon(painter, RowIconLeft, IconSize);
            }

            var textColor = isDisabled ? theme.ContrastSoft : theme.Contrast;
            DrawText(painter, Place.X + TextLeft, textColor);

            if (KeysText != null)
            {
                var color = isHighlighted ? theme.Contrast : theme.ContrastSoft;
                DrawText(painter, KeysText, Place.Right - Scale.ToPixels(ShortcutSpaceRight) - GetWidth(KeysText), color);
            }
        }
    }

    /// <summary>Arranges <see cref="Menu"/> and <see cref="MenuItem"/> from left to right in the title bar. All texts are left out at once when one doesn't fit.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for automation.</param>
    public static Scope MenuBar(this Ui ui, string name, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var bar = ui.Add<Bar>(Role.MenuBar, name, file, line, new LayoutStyle { Arrangement = Arrangement.Row, CollapsesX = true });
        return ui.Enter(bar, file, line);
    }

    /// <summary>Shows an item of the menu bar that opens a menu. The content is built even while the menu is closed, for the shortcuts of the items.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="text">Text of the item, which is also the name of the menu for automation.</param>
    /// <param name="icon">Icon before the text.</param>
    /// <param name="accessKey">Letter in upper case that opens the menu together with Alt, or null.</param>
    public static Scope Menu(this Ui ui, string text, Icon icon, char? accessKey = null, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var title = Add<Title>(ui, text, icon, accessKey, file, line);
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
        => ui.OpenPopup<Popup>(opener, Role.Menu, new LayoutStyle { Padding = new Edges(MenuPadding) }, file, line);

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
            if (icon != null)
            {
                ui.PrepareMenuIcon(icon);
            }

            return isPressed;
        }

        if (ui.Parent is Bar)
        {
            return Add<BarItem>(ui, text, icon, accessKey, file, line).IsClicked || isPressed;
        }

        var height = icon == null ? RowHeightWithoutIcon : RowHeight;
        var row = Add<Row>(ui, text, icon, accessKey, file, line, new LayoutStyle { Width = Sizing.Grow, Height = Sizing.Fixed(height) });
        row.SetShortcut(ui, shortcut);
        return row.IsClicked || isPressed;
    }

    /// <summary>Rasterizes the icon of an item in a closed menu ahead, or the icon would show later than the menu. Call in each build.</summary>
    public static void PrepareMenuIcon(this Ui ui, Icon icon) => ui.Fonts.GetIcon(icon, ui.Scale.ToPixels(IconSize));

    private static T Add<T>(Ui ui, string text, Icon? icon, char? accessKey, string file, int line, in LayoutStyle style = default) where T : Item, new()
    {
        var item = ui.Add<T>(Role.MenuItem, text, file, line, style);
        item.AccessKey = accessKey;
        item.ShowsAccessKey = ui.Layers.ShowsAccessKey(item);
        item.Icon = icon;
        item.Text = ui.Fonts.Shape(text);
        item.FontSize = ui.Scale.ToFontPixels(Theme.GetFontSize(TextSize.Small));
        item.Scale = ui.Scale;
        return item;
    }
}
