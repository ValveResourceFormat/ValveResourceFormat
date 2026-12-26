using System.Drawing;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Title bar that the app draws, with the logo at the left end.</summary>
public static class TitleBarControl
{
    // Sizes in pixels at 100% scale
    private const int BarHeight = 48;
    private const int SpaceBelow = 4;
    private const int LogoSize = 32;

    private static readonly Edges LogoPadding = new(Left: 4, Top: 8, Right: 4, Bottom: 8);

    private sealed class Bar : Control
    {
        /// <summary>Height of the part that moves the window, in pixels.</summary>
        public int MovingHeight { get; set; }

        public override void Draw(Painter painter)
        {
            painter.TitleBar = painter.TitleBar with { Height = MovingHeight };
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

    /// <summary>Arranges the content of the title bar from left to right, over the whole width, with free space below.</summary>
    public static Scope TitleBar(this Ui ui, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var bar = ui.Add<Bar>(Role.TitleBar, "Title bar", file, line, new LayoutStyle
        {
            Arrangement = Arrangement.Row,
            Width = Sizing.Grow,
            Height = Sizing.Fixed(BarHeight + SpaceBelow),
        });

        bar.MovingHeight = ui.Scale.ToPixels(BarHeight);
        return ui.Enter(bar, file, line);
    }

    /// <summary>Shows the logo, which takes no focus.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="icon">Picture of the logo.</param>
    /// <param name="name">Name for automation.</param>
    /// <returns>Whether the user clicked the logo with the left or right button.</returns>
    public static bool TitleBarLogo(this Ui ui, Icon icon, string name, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        using (ui.OpenContainer(new LayoutStyle { Padding = LogoPadding }, file, line))
        {
            var logo = ui.Add<Logo>(Role.Button, name, file, line, new LayoutStyle { Width = Sizing.Fixed(LogoSize), Height = Sizing.Fixed(LogoSize) });

            logo.Icon = icon;
            return logo.IsClicked;
        }
    }
}
