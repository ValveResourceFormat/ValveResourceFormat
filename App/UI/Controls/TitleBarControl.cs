using System.Drawing;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Title bar that the app draws, with the logo at the left end.</summary>
public static class TitleBarControl
{
    // Sizes in pixels at 100% scale
    private const int RowHeight = 38;
    private const int LogoSize = 58;
    private const int LogoPadding = 6;

    private sealed class Bar : Control
    {
        public override void Draw(Painter painter)
        {
            painter.TitleBar = painter.TitleBar with { Height = Place.Height };
            painter.Box(Place, Theme.Current.App);
        }
    }

    private sealed class Logo : PressableControl
    {
        public Icon? Icon { get; set; }

        public override bool TakesFocus => false;

        public override bool TakesButton(MouseButton button) => button is MouseButton.Left or MouseButton.Right;

        public override PointerShape PointerShape => PointerShape.Arrow;

        public override void Draw(Painter painter)
        {
            painter.TitleBar = painter.TitleBar with { Logo = Place };
            painter.Icon(Place, Icon!);
        }
    }

    /// <summary>Arranges the logo and a column of rows from left to right, over the whole width.</summary>
    public static Scope TitleBar(this Ui ui, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var bar = ui.Add<Bar>(Role.TitleBar, "Title bar", file, line, new LayoutStyle { Arrangement = Arrangement.Row, Width = Sizing.Grow });
        return ui.Enter(bar, file, line);
    }

    /// <summary>Arranges menu bar and buttons from left to right, in the upper row of the title bar.</summary>
    public static Scope TitleRow(this Ui ui, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        => ui.OpenContainer(new LayoutStyle { Arrangement = Arrangement.Row, Height = Sizing.Fixed(RowHeight) }, file, line);

    /// <summary>Shows the logo, which takes no focus.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="icon">Picture of the logo.</param>
    /// <param name="name">Name for automation.</param>
    /// <returns>Whether the user clicked the logo with the left or right button.</returns>
    public static bool TitleBarLogo(this Ui ui, Icon icon, string name, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        // No padding below, which could round to more than the height of the rows
        var padding = new Edges(LogoPadding, LogoPadding, 0, 0);

        using (ui.OpenContainer(new LayoutStyle { Width = Sizing.Fixed(LogoSize + LogoPadding * 2), Padding = padding }, file, line))
        {
            var logo = ui.Add<Logo>(Role.Button, name, file, line, new LayoutStyle { Width = Sizing.Fixed(LogoSize), Height = Sizing.Fixed(LogoSize) });

            logo.Icon = icon;
            return logo.IsClicked;
        }
    }
}
