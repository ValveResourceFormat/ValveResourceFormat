using System.Drawing;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Button that is filled with a color.</summary>
public static class ColorButtonControl
{
    private sealed class State : PressableControl
    {
        public Color Color { get; set; }

        /// <inheritdoc cref="Ui.FieldSize"/>
        public Size FieldSize { get; set; }

        public override string? Value => HexColorFieldControl.Format(Color);

        protected override ReadOnlySpan<char> HiddenText => Name;

        public override PointerShape PointerShape => PointerShape.Hand;

        /// <summary>Measures a button as large as a field.</summary>
        public override Measurement Measure(int width) => new(Math.Min(width, FieldSize.Width), FieldSize.Height);

        public override void Draw(Painter painter)
        {
            var fill = Look.State == ControlState.Disabled ? Theme.Mix(Color, Theme.Current.App, 0.5f) : Color;
            painter.Frame(Place, fill, Look);
        }
    }

    /// <summary>Shows a button for a color, which takes a share of the free width.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for the tooltip and automation. Empty in a row that has a name.</param>
    /// <param name="color">Opaque color that fills the button.</param>
    /// <returns>Whether the user pressed the button.</returns>
    public static bool ColorButton(this Ui ui, string name, Color color, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        var button = ui.Add<State>(Role.Button, name, file, line, new LayoutStyle { Width = Sizing.Grow, Padding = Theme.FramePadding });

        button.Color = color;
        button.FieldSize = ui.FieldSize;
        return button.IsClicked;
    }
}
