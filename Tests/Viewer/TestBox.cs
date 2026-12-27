using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace Tests.Viewer
{
    /// <summary>Control with content that wraps like text, and gets higher when the width shrinks.</summary>
    internal sealed class TestBox : Control
    {
        /// <summary>Width of the content on one line, in pixels.</summary>
        public int ContentWidth { get; set; }

        public int SmallestWidth { get; set; }

        /// <summary>Height of a line in pixels.</summary>
        public int LineHeight { get; set; }

        public int MeasureCount { get; private set; }

        public int DrawCount { get; private set; }

        /// <summary>Gives the content a size that never shrinks.</summary>
        public void SetSize(int width, int height)
        {
            ContentWidth = width;
            SmallestWidth = width;
            LineHeight = height;
        }

        public override Measurement Measure(int width)
        {
            MeasureCount++;

            var lines = Math.Max(1, (int)Math.Ceiling(ContentWidth / (double)Math.Max(width, 1)));
            return new Measurement(ContentWidth, lines * LineHeight, SmallestWidth);
        }

        public override void Draw(Painter painter) => DrawCount++;
    }
}
