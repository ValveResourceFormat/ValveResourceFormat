using System.Drawing;
using System.Runtime.CompilerServices;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Text;

namespace ValveResourceFormat.UI.Controls;

/// <summary>Lines of text that the user only reads. They take no focus, and the wheel scrolls the area around.</summary>
public static class LineListControl
{
    private sealed class State : Control
    {
        /// <summary>Smallest distance between both texts of a line, in pixels at 100% scale.</summary>
        private const int TextGap = 6;

        private ListLine[] Lines = [];

        /// <summary>Both texts of each of the <see cref="Lines"/>.</summary>
        private readonly List<(ShapedText Text, ShapedText EndText)> Texts = [];

        /// <summary>Number of lines that the height is for.</summary>
        private int RowCount;

        /// <summary>Font size in pixels per em.</summary>
        private int FontSize;

        /// <summary>Height of a line in pixels.</summary>
        private int LineHeight;

        /// <summary>Index of the line under the pointer, or -1.</summary>
        private int PointedLine = -1;

        /// <summary>Whole text of the line under the pointer when it is cut, or else an empty text.</summary>
        private string PointedText = string.Empty;

        public override bool HasRows => Total > 0;

        public override int PointedPart => PointedLine;

        protected override ReadOnlySpan<char> HiddenText => PointedText;

        public override void BeforeBuild()
        {
            Lines = [];
            Total = 0;
        }

        /// <summary>Sets the lines. Call in each build.</summary>
        public void Update(Ui ui, ListLine[] lines, int? rowCount)
        {
            Lines = lines;
            Total = lines.Length;
            RowCount = rowCount ?? lines.Length;
            FontSize = ui.Scale.ToFontPixels(TextSize.Normal);
            LineHeight = ui.Fonts.GetLineHeight(FontSize);

            Texts.Clear();

            foreach (var line in lines)
            {
                Texts.Add((ui.Fonts.Shape(line.Text), ui.Fonts.Shape(line.EndText)));
            }
        }

        public override Measurement Measure(int width) => new(0, RowCount * LineHeight);

        public override void Animate(Ui ui)
        {
            PointedLine = -1;
            PointedText = string.Empty;

            if (ui.Pointer is { } position && IsAt(position))
            {
                PointedLine = (position.Y - Place.Y) / LineHeight;
            }
        }

        public override void Draw(Painter painter)
        {
            painter.ClipTo(Place);

            for (var i = 0; i < Lines.Length; i++)
            {
                DrawLine(painter, i);
            }
        }

        private void DrawLine(Painter painter, int index)
        {
            var theme = Theme.Current;
            var line = Lines[index];
            var (text, endText) = Texts[index];

            var place = new Rectangle(Place.X, Place.Y + index * LineHeight, Place.Width, LineHeight);
            var color = line.IsSoft || !IsEnabled ? theme.ContrastSoft : theme.Contrast;

            if (line.EndText.Length > 0)
            {
                var endWidth = endText.Measure(FontSize, int.MaxValue).Width;
                painter.UncutText(new Point(place.Right - endWidth, place.Y), endText, FontSize, theme.ContrastSoft);
                place.Width = Math.Max(place.Width - endWidth - Scale.ToPixels(TextGap), 0);
            }

            painter.CutText(place, text, FontSize, color, ItemText.GetCut(line.Text));

            if (IsCut && index == PointedLine)
            {
                PointedText = line.Text;
            }

            // Set by the painter for each line on its own
            IsCut = false;
        }

        public override RowEntry DescribeRow(int row)
        {
            var line = Lines[row];
            return new RowEntry(row, line.Text) { Cells = line.EndText.Length > 0 ? [line.EndText] : [] };
        }
    }

    /// <summary>Shows lines of text that can't be selected or scrolled. A cut text has a tooltip.</summary>
    /// <param name="ui">Builder of the content.</param>
    /// <param name="name">Name for automation.</param>
    /// <param name="lines">Lines from top to bottom.</param>
    /// <param name="rowCount">Number of lines that the height is always for, or null for the height of <paramref name="lines"/>.</param>
    public static void LineList(this Ui ui, string name, ListLine[] lines, int? rowCount = null, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        => ui.Add<State>(Role.ListBox, name, file, line, new LayoutStyle { Width = Sizing.Grow }).Update(ui, lines, rowCount);
}
