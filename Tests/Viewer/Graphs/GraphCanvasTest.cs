using System.Linq;
using System.Threading.Tasks;
using SkiaSharp;
using ValveResourceFormat.App.Graphs;
using ValveResourceFormat.Graphs;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Text;

namespace Tests.Viewer
{
    /// <summary>Tests of the texts and shapes that the drawing of a graph keeps between two pictures.</summary>
    public sealed class GraphCanvasTest
    {
        /// <summary>Creates a graph with each kind of row and wire.</summary>
        private static GraphDocument CreateGraph()
        {
            var document = new GraphDocument();
            var hub = document.AddNode(new GraphNode { Title = "Hub", Subtitle = "logic_relay", Category = GraphHue.Blue });
            var target = document.AddNode(new GraphNode { Title = "Target", BodyTint = GraphHue.Purple, Position = new Vector2(600, 100) });

            var hubInput = hub.AddInput("Trigger", GraphHue.Cyan);
            var hubOutput = hub.AddOutput("OnTrigger", GraphHue.Orange);
            hub.AddInput("Free", GraphHue.Teal);
            hub.AddText("Text");
            hub.AddMessage("Message");
            hub.AddResourceRow("File", "anim", GraphHue.Pink);
            hub.AddAnnotation("Note", GraphHue.Magenta);

            var targetInput = target.AddInput("Kill", GraphHue.Cyan);
            var targetOutput = target.AddOutput("Out", GraphHue.Cyan);

            document.Connect(hubOutput, targetInput, label: "once");
            document.Connect(targetOutput, hubInput, dashed: true);
            document.Connect(hubOutput, hubInput);
            return document;
        }

        private static void Draw(GraphCanvas canvas, SKCanvas target)
            => canvas.Draw(new GraphFrame(target, new SKRect(-100, -100, 900, 400), Zoom: 1, PixelsPerUnit: 1));

        private static byte[] GetPixels(GraphCanvas canvas)
        {
            using var bitmap = new SKBitmap(900, 400);
            using var target = new SKCanvas(bitmap);
            Draw(canvas, target);
            return bitmap.Bytes;
        }

        private static byte[] GetFreshPixels(GraphDocument document, GraphPalette palette, bool isStraight = false)
        {
            using var canvas = new GraphCanvas(document, palette) { HasStraightWires = isStraight };
            return GetPixels(canvas);
        }

        [Test]
        public async Task ChangesShowAtOnce()
        {
            var document = CreateGraph();
            var palette = new GraphPalette(Theme.Dark);
            using var canvas = new GraphCanvas(document, palette);
            var first = GetPixels(canvas);

            var node = document.Nodes[1];
            node.Position += new Vector2(50, 90);
            document.ReanchorWireWaypoints(node);
            var moved = GetPixels(canvas);
            var freshMoved = GetFreshPixels(document, palette);

            node.Title = "Another title that makes the node wider";
            var renamed = GetPixels(canvas);
            var freshRenamed = GetFreshPixels(document, palette);

            palette = new GraphPalette(Theme.Light);
            canvas.Palette = palette;
            var light = GetPixels(canvas);
            var freshLight = GetFreshPixels(document, palette);

            canvas.HasStraightWires = true;
            var straight = GetPixels(canvas);
            var freshStraight = GetFreshPixels(document, palette, isStraight: true);

            await Assert.That(moved.SequenceEqual(first)).IsFalse();
            await Assert.That(moved.SequenceEqual(freshMoved)).IsTrue();
            await Assert.That(renamed.SequenceEqual(freshRenamed)).IsTrue();
            await Assert.That(light.SequenceEqual(freshLight)).IsTrue();
            await Assert.That(straight.SequenceEqual(light)).IsFalse();
            await Assert.That(straight.SequenceEqual(freshStraight)).IsTrue();
        }

        [Test]
        public async Task DrawingAgainAllocatesNothing()
        {
            var document = CreateGraph();
            document.SelectNode(document.Nodes[0]);
            using var canvas = new GraphCanvas(document, new GraphPalette(Theme.Dark));
            using var bitmap = new SKBitmap(900, 400);
            using var target = new SKCanvas(bitmap);

            for (var i = 0; i < 3; i++)
            {
                Draw(canvas, target);
            }

            var before = GC.GetAllocatedBytesForCurrentThread();
            Draw(canvas, target);
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

            await Assert.That(allocated).IsEqualTo(0);
        }

        /// <summary>The font of the app lacks some of the characters.</summary>
        [Test]
        [Arguments("OnTrigger → !activator")]
        [Arguments("门控制器 (トリガー)")]
        [Arguments("a\tb 😀❤️ c")]
        public async Task TextEndsWhereItWasMeasured(string text)
        {
            var font = new GraphFont(new Fonts().RegularTypeface, 40, SKFontManager.Default.MatchCharacter);
            var width = font.MeasureText(text);

            using var blob = font.CreateText(text + "|");
            using var end = font.CreateText("|");
            using var paint = new SKPaint();

            var lastColumn = FindLastColumn(blob!, 0, paint);
            var expectedColumn = FindLastColumn(end!, width, paint);

            await Assert.That(lastColumn).IsEqualTo(expectedColumn).Within(1);
        }

        private static int FindLastColumn(SKTextBlob text, float x, SKPaint paint)
        {
            using var bitmap = new SKBitmap(1200, 80, SKColorType.Alpha8, SKAlphaType.Premul);
            using var canvas = new SKCanvas(bitmap);
            canvas.DrawText(text, x, 50, paint);

            var last = bitmap.GetPixelSpan().LastIndexOfAnyExcept((byte)0);
            var column = 0;

            for (var i = 0; i <= last; i++)
            {
                if (bitmap.GetPixelSpan()[i] != 0)
                {
                    column = Math.Max(column, i % bitmap.RowBytes);
                }
            }

            return column;
        }
    }
}
