using System.Drawing;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Menu bar in the title bar, and the menus that open from it.</summary>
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
    private const int RowSpaceRight = 29;
    private const int ShortcutSpaceLeft = 15;
    private const int ShortcutSpaceRight = 8;

    /// <summary>Corner radius of the highlight, which keeps the corners inside of the round ones of the menu.</summary>
    private const int RowRadius = 4;

    /// <summary>Space around the rows of a menu, including the line at the edge.</summary>
    private const int MenuPadding = 2;

    private sealed class Bar : Control
    {
        public override void Draw(Painter painter) => painter.TitleBar = painter.TitleBar with { MenuBar = Place };
    }

    private abstract class Item : PressableControl
    {
        public Icon? Icon { get; set; }

        public ShapedText? Text { get; set; }

        /// <summary>Font size in pixels per em.</summary>
        public int FontSize { get; set; }

        public Scale Scale { get; set; }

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
            var top = Place.Y + (Place.Height - text.Font.GetLineHeight(FontSize)) / 2;
            painter.UncutText(new Point(left, top), text, FontSize, color);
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
                DrawText(painter, Text!, Place.X + TextLeft, theme.Contrast);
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
                ui.Layers.Open(this);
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

    /// <summary>Background and title of an open menu.</summary>
    private sealed class Popup : Control
    {
        public override bool TakesFocus => false;

        public override PointerShape PointerShape => PointerShape.Arrow;

        public override void Draw(Painter painter)
        {
            var theme = Theme.Current;
            var title = (Title)Parent!;

            painter.TitleBar = painter.TitleBar with { OpenMenu = Place };
            painter.Shadow(Place, Theme.MenuRadius);
            painter.Box(Place, theme.AppMiddle, Theme.MenuRadius);
            painter.Border(Place, theme.Border, radius: Theme.MenuRadius);
            title.DrawOpen(painter);
        }
    }

    /// <summary>Row of a menu.</summary>
    private sealed class Row : Item
    {
        private Shortcut? Shortcut;
        private string? Keys;
        private ShapedText? KeysText;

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
            var rowWidth = Scale.ToPixels(RowTextLeft) + GetWidth(Text!);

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
            var isHighlighted = Look.State != ControlState.Normal;

            if (isHighlighted)
            {
                painter.Box(Place, theme.HoverAccent, RowRadius);
                painter.Border(Place, theme.Accent, radius: RowRadius);
            }

            DrawIcon(painter, RowIconLeft, IconSize);
            DrawText(painter, Text!, Place.X + Scale.ToPixels(RowTextLeft), theme.Contrast);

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
    public static Scope Menu(this Ui ui, string text, Icon icon, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var title = Add<Title>(ui, text, icon, file, line);
        title.IsOpen = ui.Layers.Opener == title;

        // A menu closes before the build that returns the chosen item
        var hasChosenItem = ui.UsedControl?.Parent is Popup popup && popup.Parent == title;

        if (!title.IsOpen && !hasChosenItem)
        {
            return ui.EnterParent(title, file, line);
        }

        return ui.OpenPopup<Popup>(title, Role.Menu, text, new LayoutStyle { Padding = new Edges(MenuPadding) }, file, line);
    }

    /// <summary>Shows an item of a menu, or a button in the menu bar.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="text">Text of the item, which is also the name for automation.</param>
    /// <param name="icon">Icon before the text.</param>
    /// <param name="shortcut">Key that does the same wherever the focus is, or null.</param>
    /// <returns>Whether the user chose the item or pressed the key. The menu is closed then, and the focus is back.</returns>
    public static bool MenuItem(this Ui ui, string text, Icon icon, Shortcut? shortcut = null, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var isPressed = shortcut is { } key && ui.Shortcut(key);

        if (ui.Parent is Title)
        {
            // Rasterize the icon of a closed menu ahead, or it would show later than the menu
            ui.Fonts.GetIcon(icon, ui.Scale.ToPixels(IconSize));
            return isPressed;
        }

        if (ui.Parent is Bar)
        {
            return Add<BarItem>(ui, text, icon, file, line).IsClicked || isPressed;
        }

        var row = Add<Row>(ui, text, icon, file, line, new LayoutStyle { Width = Sizing.Grow, Height = Sizing.Fixed(RowHeight) });
        row.SetShortcut(ui, shortcut);
        return row.IsClicked || isPressed;
    }

    private static T Add<T>(Ui ui, string text, Icon icon, string file, int line, in LayoutStyle style = default) where T : Item, new()
    {
        var item = ui.Add<T>(Role.MenuItem, text, file, line, style);
        item.Icon = icon;
        item.Text = ui.Fonts.Shape(text);
        item.FontSize = ui.Scale.ToFontPixels(Theme.GetFontSize(TextSize.Small));
        item.Scale = ui.Scale;
        return item;
    }
}
