using System.Drawing;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Title bar that the app draws, with a title row above the tab bar.</summary>
public static class TitleBarControl
{
    // Sizes in pixels at 100% scale

    /// <summary>Height of the menu bar and the buttons, unless a large font needs more.</summary>
    private const int RowHeight = 35;

    /// <summary>Space between the menu bar and the tab bar.</summary>
    private const int RowGap = 3;

    private sealed class Bar : Control
    {
        public override void Draw(Painter painter)
        {
            painter.Box(Place, Theme.Current.App);
            painter.RoundCornersBelow(Place, Theme.Current.App, Theme.LargeRadius);
        }
    }

    private sealed class Logo : PressableControl
    {
        public Icon? Icon { get; set; }

        protected override ReadOnlySpan<char> HiddenText => Name;

        public override bool TakesFocus => false;

        public override bool TakesButton(MouseButton button) => button is MouseButton.Left or MouseButton.Right;

        public override void Draw(Painter painter) => painter.Icon(Place, Icon!);
    }

    /// <summary>Arranges rows from top to bottom, over the whole width.</summary>
    public static Scope TitleBar(this Ui ui, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var bar = ui.Add<Bar>(Role.TitleBar, "Title bar", file, line, new LayoutStyle { Width = Sizing.Grow });
        return ui.Enter(bar, file, line);
    }

    /// <summary>Arranges logo, name, menu bar and buttons from left to right, in the upper row of the title bar.</summary>
    public static Scope TitleRow(this Ui ui, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var style = new LayoutStyle
        {
            Arrangement = Arrangement.Row,
            Height = new Sizing(Grows: false, Smallest: RowHeight + RowGap, FitsContent: true),
            Padding = new Edges(0, 0, 0, RowGap),
            AlignY = Alignment.Center,
        };

        return ui.OpenContainer(style, file, line);
    }

    /// <summary>Shows the logo, which takes no focus.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="icon">Picture of the logo.</param>
    /// <param name="name">Name for automation.</param>
    /// <returns>Lower left corner of the logo in pixels of the window, or null without a left or right click.</returns>
    public static Point? TitleBarLogo(this Ui ui, Icon icon, string name, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        using (ui.OpenContainer(new LayoutStyle { Padding = new Edges(Theme.Spacing, 0, 0, 0) }, file, line))
        {
            var size = Sizing.Fixed(Theme.TitleBarIconSize);
            var logo = ui.Add<Logo>(Role.Button, name, file, line, new LayoutStyle { Width = size, Height = size });

            logo.Icon = icon;
            return logo.IsClicked ? new Point(logo.Place.Left, logo.Place.Bottom) : null;
        }
    }

    /// <summary>Shows the name of the app in bold, which is left out as a whole in a narrow window.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name of the app.</param>
    public static void TitleBarName(this Ui ui, string name, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var padding = new Edges(Theme.Spacing, 0, Theme.SmallSpacing, 0);

        using (ui.OpenContainer(new LayoutStyle { Padding = padding, HideOrder = 1 }, file, line))
        {
            ItemText.Add(ui, name, TextSize.Small, default, TextFont.Bold, file, line);
        }
    }
}
