using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using Source2Viewer.UI.Core;

namespace Tests.Viewer
{
    public class LayoutTest
    {
        private static readonly LayoutStyle Growing = new() { Width = Sizing.Grow, Height = Sizing.Grow };

        private readonly Layout layout = new();
        private readonly List<TestBox> boxes = [];

        public LayoutTest() => layout.Begin(new Scale(1));

        /// <summary>Adds a box whose content is on one line.</summary>
        private TestBox AddBox(int width, int height = 10, int smallestWidth = 0, LayoutStyle style = default)
        {
            var box = new TestBox { ContentWidth = width, LineHeight = height, SmallestWidth = smallestWidth };
            layout.Add(style, box);
            boxes.Add(box);
            return box;
        }

        private void Enter(LayoutStyle style, Control? control = null) => layout.Enter(layout.Add(style, control));

        private string GetWidths() => string.Join(' ', boxes.Select(box => box.Place.Width));

        private string GetHeights() => string.Join(' ', boxes.Select(box => box.Place.Height));

        /// <summary>Upper left corners of the boxes.</summary>
        private string GetCorners() => string.Join(' ', boxes.Select(box => $"{box.Place.X},{box.Place.Y}"));

        [Test]
        [Arguments(130, "100 30")]
        [Arguments(200, "100 100")]
        [Arguments(301, "150 151")]
        public async Task SmallestChildGrowsFirst(int width, string expected)
        {
            Enter(new() { Arrangement = Arrangement.Row });
            AddBox(100, style: Growing);
            AddBox(20, style: Growing);
            layout.Calculate(new Size(width, 100));

            await Assert.That(GetWidths()).IsEqualTo(expected);
        }

        [Test]
        [Arguments(400, "250 100 50")]
        [Arguments(300, "150 100 50")]
        [Arguments(230, "90 90 50")]
        [Arguments(200, "75 75 50")]
        [Arguments(130, "50 50 30")]
        public async Task LargestChildShrinksFirst(int width, string expected)
        {
            Enter(new() { Arrangement = Arrangement.Row });
            AddBox(300, smallestWidth: 50);
            AddBox(100, smallestWidth: 50);
            AddBox(50);
            layout.Calculate(new Size(width, 100));

            await Assert.That(GetWidths()).IsEqualTo(expected);
        }

        [Test]
        public async Task ManyEqualChildrenShareEveryPixel()
        {
            Enter(new() { Arrangement = Arrangement.Row });

            for (var i = 0; i < 700; i++)
            {
                AddBox(0, style: Growing);
            }

            layout.Calculate(new Size(1000, 100));
            var sizes = boxes.Select(box => box.Place.Width).ToHashSet();

            await Assert.That(boxes.Sum(box => box.Place.Width)).IsEqualTo(1000);
            await Assert.That(sizes.SetEquals([1, 2])).IsTrue();
        }

        [Test]
        public async Task ChildGrowsOnlyToItsLimit()
        {
            Enter(new() { Arrangement = Arrangement.Row });
            AddBox(10, style: new() { Width = new Sizing(Grows: true, Largest: 40) });
            AddBox(10, style: Growing);
            AddBox(10, style: new() { Width = Sizing.Fixed(25) });
            layout.Calculate(new Size(200, 100));

            await Assert.That(GetWidths()).IsEqualTo("40 135 25");
        }

        [Test]
        public async Task FixedSizeOfZeroStaysEmpty()
        {
            Enter(new() { Arrangement = Arrangement.Row });
            AddBox(10, style: new() { Width = Sizing.Fixed(0) });
            AddBox(10);
            layout.Calculate(new Size(200, 100));

            await Assert.That(GetWidths()).IsEqualTo("0 10");
        }

        [Test]
        [Arguments("Start")]
        [Arguments("Center")]
        [Arguments("End")]
        public async Task ContentThatDoesNotFitBeginsAtTheStart(string alignment)
        {
            var align = Enum.Parse<Alignment>(alignment);
            Enter(new()
            {
                Arrangement = Arrangement.Row,
                Width = Sizing.Fixed(100),
                Height = Sizing.Fixed(50),
                Padding = new Edges(7),
                Gap = 5,
                AlignX = align,
                AlignY = align,
            });
            AddBox(60, 90, smallestWidth: 60);
            AddBox(80, 10, smallestWidth: 80);
            layout.Calculate(new Size(100, 50));

            await Assert.That(GetWidths()).IsEqualTo("60 80");
            await Assert.That(boxes[0].Place.Location).IsEqualTo(new Point(7, 7));
            await Assert.That(boxes[1].Place.X).IsEqualTo(72);
        }

        [Test]
        [Arguments("Start", "10,10 40,10")]
        [Arguments("Center", "72,40 102,42")]
        [Arguments("End", "135,70 165,75")]
        public async Task FreeSpaceGoesBesideTheChildren(string alignment, string expected)
        {
            var align = Enum.Parse<Alignment>(alignment);
            Enter(new()
            {
                Arrangement = Arrangement.Row,
                Width = Sizing.Grow,
                Height = Sizing.Grow,
                Padding = new Edges(10),
                Gap = 5,
                AlignX = align,
                AlignY = align,
            });
            AddBox(25, 20);
            AddBox(25, 15);
            layout.Calculate(new Size(200, 100));

            await Assert.That(GetCorners()).IsEqualTo(expected);
        }

        [Test]
        public async Task WrappedContentKeepsAllOfItsLines()
        {
            Enter(new() { Height = Sizing.Grow, Width = Sizing.Grow });
            AddBox(300, 10, smallestWidth: 40);
            AddBox(90, 10);
            AddBox(0, 0, style: Growing);
            layout.Calculate(new Size(100, 35));

            // The first one needs three lines, so the window is too low and nothing is left for the last one
            await Assert.That(GetWidths()).IsEqualTo("100 90 100");
            await Assert.That(GetHeights()).IsEqualTo("30 10 0");
            await Assert.That(GetCorners()).IsEqualTo("0,0 0,30 0,40");
        }

        [Test]
        public async Task ContentIsMeasuredTwiceHoweverDeepItIs()
        {
            for (var i = 0; i < 20; i++)
            {
                Enter(new() { Arrangement = i % 2 == 0 ? Arrangement.Row : Arrangement.Form });
            }

            var box = AddBox(300);
            layout.Calculate(new Size(100, 100));

            await Assert.That(box.MeasureCount).IsEqualTo(2);
            await Assert.That(box.Place).IsEqualTo(new Rectangle(0, 0, 100, 30));
        }

        [Test]
        public async Task ContainerGrowsWithItsContent()
        {
            Enter(new() { Arrangement = Arrangement.Row });
            AddBox(30);
            Enter(default);
            Enter(new() { Arrangement = Arrangement.Row });
            AddBox(0, style: Growing);
            layout.Calculate(new Size(200, 100));

            await Assert.That(boxes[1].Place).IsEqualTo(new Rectangle(30, 0, 170, 100));
        }

        [Test]
        public async Task ContainerGrowsNoFurtherThanItsContent()
        {
            // A row with a label and a field, and a button behind it
            Enter(new() { Arrangement = Arrangement.Row });
            Enter(new() { Arrangement = Arrangement.Row });
            AddBox(50);
            AddBox(0, style: new() { Width = new Sizing(Grows: true, Largest: 100) });
            layout.Leave();
            AddBox(40);
            layout.Leave();

            // The same with a field behind it that takes the rest
            Enter(new() { Arrangement = Arrangement.Row });
            Enter(new() { Arrangement = Arrangement.Row });
            AddBox(50);
            AddBox(0, style: new() { Width = new Sizing(Grows: true, Largest: 100) });
            layout.Leave();
            AddBox(0, style: new() { Width = Sizing.Grow });
            layout.Leave();

            // A column with a list, and a button below it
            Enter(default);
            AddBox(30, 0, style: new() { Height = new Sizing(Grows: true, Largest: 70) });
            layout.Leave();
            AddBox(30);
            layout.Calculate(new Size(600, 500));

            await Assert.That(GetWidths()).IsEqualTo("50 100 40 50 100 450 30 30");
            await Assert.That(GetCorners()).IsEqualTo("0,0 50,0 150,0 0,10 50,10 150,10 0,20 0,90");
        }

        [Test]
        public async Task PaddingIsOnItsOwnSide()
        {
            var container = new TestBox();
            Enter(new() { Padding = new Edges(1, 2, 4, 8) }, container);
            AddBox(10, 20);
            layout.Calculate(new Size(100, 100));

            await Assert.That(container.Place).IsEqualTo(new Rectangle(0, 0, 15, 30));
            await Assert.That(boxes[0].Place).IsEqualTo(new Rectangle(1, 2, 10, 20));
        }

        [Test]
        [Arguments(200, "0,0 60,0 120,0", "50 50 50")]
        [Arguments(169, "0,0 60,0 0,30", "50 50 50")]
        [Arguments(100, "0,0 0,20 0,50", "50 50 50")]
        [Arguments(30, "0,0 0,30 0,60", "30 30 30")]
        public async Task RowGoesOnInANextLine(int width, string corners, string widths)
        {
            Enter(new() { Arrangement = Arrangement.WrappingRow, Gap = 10 });
            AddBox(50, 10);
            AddBox(50, 20);
            AddBox(50, 10);
            layout.Leave();
            var below = AddBox(5);
            layout.Calculate(new Size(width, 300));
            boxes.RemoveAt(3);

            await Assert.That(GetWidths()).IsEqualTo(widths);

            // At a width of 30, each of the boxes has two lines
            await Assert.That(GetCorners()).IsEqualTo(width == 30 ? "0,0 0,30 0,80" : corners);
            await Assert.That(below.Place.Top).IsEqualTo(boxes[2].Place.Bottom + (width == 200 ? 10 : 0));
        }

        [Test]
        public async Task LinesOfARowShareTheirOwnSpace()
        {
            Enter(new() { Arrangement = Arrangement.WrappingRow, Gap = 10 });
            AddBox(50);
            AddBox(40, style: new() { Width = Sizing.Grow });
            AddBox(60);
            AddBox(20, 30, style: new() { Width = Sizing.Grow });
            layout.Calculate(new Size(120, 100));

            await Assert.That(GetWidths()).IsEqualTo("50 60 60 50");
            await Assert.That(GetCorners()).IsEqualTo("0,0 60,0 0,20 70,20");
        }

        [Test]
        public async Task WrappingRowIsAsHighAsItsLines()
        {
            Enter(new() { Arrangement = Arrangement.WrappingRow });
            AddBox(20, 30);
            AddBox(0, 0, style: Growing);
            layout.Leave();

            Enter(new() { Arrangement = Arrangement.WrappingRow });
            Enter(new() { ClipsY = true });
            AddBox(20, 50);
            layout.Leave();
            layout.Leave();
            AddBox(20);

            // Once with free height, and once with too little of it
            layout.Calculate(new Size(100, 200));
            var highWindow = $"{GetHeights()}, {GetCorners()}";
            layout.Calculate(new Size(100, 60));
            var lowWindow = $"{GetHeights()}, {GetCorners()}";

            await Assert.That(highWindow).IsEqualTo("30 30 50 10, 0,0 20,0 0,30 0,80");
            await Assert.That(lowWindow).IsEqualTo(highWindow);
        }

        [Test]
        [Arguments(300, "80 200 80 200 30")]
        [Arguments(100, "80 20 80 20 30")]
        [Arguments(60, "80 20 80 20 30")]
        public async Task RowsOfAFormShareTheWidthOfTheirLabels(int width, string expected)
        {
            var label = new LayoutStyle { IsLabel = true };
            var row = new LayoutStyle { Arrangement = Arrangement.Row };
            var field = new LayoutStyle { Width = new Sizing(Grows: true, Smallest: 20, Largest: 200) };

            Enter(new() { Arrangement = Arrangement.Form });
            Enter(row);
            AddBox(35, style: label);
            AddBox(0, style: field);
            layout.Leave();
            Enter(row);
            AddBox(80, style: label);
            AddBox(0, style: field);
            layout.Leave();

            // Neither an empty row nor one without a label takes part
            Enter(row);
            layout.Leave();
            Enter(row);
            AddBox(30);
            layout.Calculate(new Size(width, 100));

            await Assert.That(GetWidths()).IsEqualTo(expected);
            await Assert.That(boxes[1].Place.X).IsEqualTo(boxes[3].Place.X);
        }

        [Test]
        public async Task ClippedContentKeepsItsSizeAndIsCut()
        {
            Enter(new() { Arrangement = Arrangement.Row });
            AddBox(30);
            Enter(new() { Arrangement = Arrangement.Row, ClipsX = true });
            AddBox(80);
            Enter(new() { ClipsX = true, ClipsY = true, Height = Sizing.Fixed(15) });
            AddBox(50, 40);
            AddBox(10, style: new() { Width = Sizing.Grow });
            layout.Calculate(new Size(120, 100));

            await Assert.That(GetWidths()).IsEqualTo("30 80 50 50");
            await Assert.That(GetHeights()).IsEqualTo("10 10 40 10");
            await Assert.That(boxes[0].Clip).IsEqualTo(new Rectangle(0, 0, 120, 100));
            await Assert.That(boxes[1].Clip).IsEqualTo(new Rectangle(30, 0, 90, 100));
            await Assert.That(boxes[2].Clip).IsEqualTo(new Rectangle(110, 0, 10, 15));
        }

        [Test]
        [Arguments(1f, 300, 10, 20, 35, 255)]
        [Arguments(1.25f, 375, 13, 25, 44, 318)]
        [Arguments(1.5f, 450, 15, 30, 53, 382)]
        [Arguments(2f, 600, 20, 40, 70, 510)]
        [Arguments(3f, 300, 30, 60, 105, 165)]
        [Arguments(6f, 90, 60, 120, 210, 0)]
        public async Task SizesFollowTheScaleInWholePixels(float scale, int windowWidth, int padding, int fixedSize, int restX, int restWidth)
        {
            layout.Begin(new Scale(scale));
            Enter(new() { Arrangement = Arrangement.Row, Padding = new Edges(10), Gap = 5 });
            AddBox(1, style: new() { Width = Sizing.Fixed(20), Height = Sizing.Fixed(20) });
            AddBox(0, style: Growing);
            layout.Calculate(new Size(windowWidth, 1000));

            await Assert.That(boxes[0].Place).IsEqualTo(new Rectangle(padding, padding, fixedSize, fixedSize));
            await Assert.That(boxes[1].Place.X).IsEqualTo(restX);
            await Assert.That(boxes[1].Place.Width).IsEqualTo(restWidth);
        }

        /// <summary>Lays out a screen with one of everything in a window that gets smaller and smaller.</summary>
        [Test]
        [Arguments(1f)]
        [Arguments(1.25f)]
        [Arguments(1.5f)]
        [Arguments(2f)]
        [Arguments(4f)]
        public async Task NothingOverlapsAtAnyWidth(float scale)
        {
            var problems = new List<string>();

            for (var width = 800; width >= 0; width -= 7)
            {
                layout.Begin(new Scale(scale));
                boxes.Clear();

                var side = new TestBox();
                var view = new TestBox();
                var toolbar = new TestBox();

                Enter(new() { Arrangement = Arrangement.Row, Gap = 3 });
                Enter(new() { Width = new Sizing(Grows: false, Smallest: 60, Largest: 220), Padding = new Edges(4), Gap = 2 }, side);
                Enter(new() { Arrangement = Arrangement.Form, Gap = 2 });

                for (var i = 0; i < 3; i++)
                {
                    Enter(new() { Arrangement = Arrangement.Row, Gap = 4, AlignY = Alignment.Center });
                    AddBox(20 + 15 * i, 14, style: new() { IsLabel = true });
                    AddBox(0, 20, style: new() { Width = new Sizing(Grows: true, Smallest: 30) });
                    layout.Leave();
                }

                layout.Leave();
                AddBox(400, 14, smallestWidth: 35);
                layout.Leave();

                Enter(new() { Width = Sizing.Grow, Height = Sizing.Grow, ClipsX = true }, view);
                Enter(new() { Arrangement = Arrangement.WrappingRow, Gap = 2, Padding = new Edges(1) }, toolbar);

                for (var i = 0; i < 8; i++)
                {
                    AddBox(30 + 9 * i, 20, smallestWidth: 25);
                }

                layout.Leave();
                AddBox(0, style: Growing);

                layout.Calculate(new Size(width, 600));

                for (var i = 0; i < boxes.Count; i++)
                {
                    for (var j = 0; j < i; j++)
                    {
                        var shared = Rectangle.Intersect(boxes[i].Place, boxes[j].Place);

                        if (shared.Width > 0 && shared.Height > 0)
                        {
                            problems.Add($"{width}: {boxes[i].Place} covers {boxes[j].Place}");
                        }
                    }

                    if (boxes[i].Place.Width < 0 || boxes[i].Place.Height < 0 || boxes[i].Place.Width < boxes[i].SmallestWidth)
                    {
                        problems.Add($"{width}: {boxes[i].Place} is too small");
                    }
                }

                if (view.Place.X != side.Place.Right + new Scale(scale).ToPixels(3))
                {
                    problems.Add($"{width}: the view at {view.Place} is not beside {side.Place}");
                }

                var isWideEnough = view.Place.X <= width;

                if (isWideEnough && view.Place.Right != width)
                {
                    problems.Add($"{width}: the view at {view.Place} doesn't fill the window");
                }
            }

            await Assert.That(problems).IsEmpty();
        }
    }
}
