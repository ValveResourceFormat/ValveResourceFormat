using System.Drawing;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Row of a legend, with the meaning of a color.</summary>
public static class LegendRowControl
{
    private static readonly LayoutStyle RowStyle = new()
    {
        Arrangement = Arrangement.Row,
        Width = Sizing.Grow,
        Gap = Theme.Spacing,
        AlignY = Alignment.Center,
    };

    /// <summary>Color in front of the text. All sizes are in pixels at 100% scale.</summary>
    private sealed class Sample : Control
    {
        private const int Width = 18;
        private const int SquareSize = 12;
        private const int SquareRadius = 3;
        private const int LineHeight = 3;
        private const int DashCount = 3;
        private const int DashWidth = 4;

        public static readonly LayoutStyle Style = new() { Width = Sizing.Fixed(Width), Height = Sizing.Fixed(SquareSize) };

        public LegendSample Shape { get; set; }

        public Color Color { get; set; }

        public override void Draw(Painter painter)
        {
            if (Shape == LegendSample.Square)
            {
                var square = Place with { X = Place.X + (Place.Width - Place.Height) / 2, Width = Place.Height };
                painter.Box(square, Color, SquareRadius);
                return;
            }

            var height = painter.Scale.ToPixels(LineHeight);
            var line = Place with { Y = Place.Y + (Place.Height - height) / 2, Height = height };

            if (Shape == LegendSample.Line)
            {
                painter.Box(line, Color);
                return;
            }

            var dashWidth = painter.Scale.ToPixels(DashWidth);

            for (var i = 0; i < DashCount; i++)
            {
                var left = (line.Width - dashWidth) * i / (DashCount - 1);
                painter.Box(line with { X = line.X + left, Width = dashWidth }, Color);
            }
        }
    }

    /// <summary>Shows a color beside a text that wraps. The color is in the middle of all lines.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="text">Meaning of the color.</param>
    /// <param name="color">Color to show.</param>
    /// <param name="sample">Shape of the color.</param>
    public static void LegendRow(this Ui ui, string text, Color color, LegendSample sample, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
    {
        using (ui.OpenContainer(RowStyle, file, line))
        {
            var shape = ui.Add<Sample>(Role.Icon, string.Empty, file, line, Sample.Style);
            shape.Shape = sample;
            shape.Color = color;

            ui.Label(text, wraps: true, file: file, line: line);
        }
    }
}
