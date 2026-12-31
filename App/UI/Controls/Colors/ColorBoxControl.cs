using System.Drawing;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Rectangle that only shows a color.</summary>
public static class ColorBoxControl
{
    private sealed class State : Control
    {
        public Color Color { get; set; }

        public override string? Value => HexColorFieldControl.Format(Color);

        protected override ReadOnlySpan<char> HiddenText => Name;

        public override void Draw(Painter painter) => painter.Box(Place, Color);
    }

    /// <summary>Shows a color without a function, as high as the row and with a share of the free width.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for the tooltip and automation.</param>
    /// <param name="color">Opaque color to show.</param>
    public static void ColorBox(this Ui ui, string name, Color color, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        => ui.Add<State>(Role.Icon, name, file, line, new LayoutStyle { Width = Sizing.Grow, Height = Sizing.Grow }).Color = color;
}
