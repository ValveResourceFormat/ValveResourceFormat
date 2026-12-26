using Source2Viewer.UI.Core;
using Source2Viewer.UI.Drawing;

namespace Tests.Viewer
{
    /// <summary>A control with content that wraps like a text: it needs less width when it gets more height.</summary>
    internal sealed class TestBox : Control
    {
        /// <summary>Width of the content on one line, in pixels.</summary>
        public int ContentWidth { get; set; }

        public int SmallestWidth { get; set; }

        /// <summary>Height of a line in pixels.</summary>
        public int LineHeight { get; set; }

        /// <summary>How often the content was measured.</summary>
        public int MeasureCount { get; private set; }

        /// <summary>How often the control was painted.</summary>
        public int DrawCount { get; private set; }

        public override Measurement Measure(int width)
        {
            MeasureCount++;

            var lines = Math.Max(1, (int)Math.Ceiling(ContentWidth / (double)Math.Max(width, 1)));
            return new Measurement(ContentWidth, lines * LineHeight, SmallestWidth);
        }

        public override void Draw(Painter painter) => DrawCount++;
    }
}
