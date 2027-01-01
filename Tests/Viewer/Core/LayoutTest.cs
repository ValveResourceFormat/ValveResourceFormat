using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using ValveResourceFormat.UI.Core;

namespace Tests.Viewer
{
    public class LayoutTest
    {
        private static readonly LayoutStyle Growing = new() { Width = Sizing.Grow, Height = Sizing.Grow };

        private readonly Layout Layout = new();
        private readonly List<TestBox> Boxes = [];

        public LayoutTest() => Layout.Begin(new Scale(1));

        /// <summary>Adds a box whose content is on one line.</summary>
        private TestBox AddBox(int width, int height = 10, int smallestWidth = 0, LayoutStyle style = default)
        {
            var box = new TestBox { ContentWidth = width, LineHeight = height, SmallestWidth = smallestWidth };
            Layout.Add(style, box);
            Boxes.Add(box);
            return box;
        }

        private void Enter(LayoutStyle style, Control? control = null) => Layout.Enter(Layout.Add(style, control));

        private string GetWidths() => string.Join(' ', Boxes.Select(box => box.Place.Width));

        /// <summary>Joins the upper left corners of the boxes.</summary>
        private string GetCorners() => string.Join(' ', Boxes.Select(box => $"{box.Place.X},{box.Place.Y}"));

        [Test]
        [Arguments(130, "100 30")]
        [Arguments(200, "100 100")]
        [Arguments(301, "150 151")]
        public async Task SmallestChildGrowsFirst(int width, string expected)
        {
            Enter(new() { Arrangement = Arrangement.Row });
            AddBox(100, style: Growing);
            AddBox(20, style: Growing);
            Layout.Calculate(new Size(width, 100));

            await Assert.That(GetWidths()).IsEqualTo(expected);
        }

        [Test]
        [Arguments(130, "105 25")]
        [Arguments(201, "140 61")]
        [Arguments(100, "80 20")]
        public async Task ChildrenThatGrowEvenlyKeepTheirDifference(int width, string expected)
        {
            Enter(new() { Arrangement = Arrangement.Row, GrowsEvenly = true });
            AddBox(100, style: Growing);
            AddBox(20, style: Growing);
            Layout.Calculate(new Size(width, 100));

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
            Layout.Calculate(new Size(width, 100));

            await Assert.That(GetWidths()).IsEqualTo(expected);
        }

        [Test]
        public async Task ContainerGrowsNoFurtherThanItsContent()
        {
            // A row with a label and a field, followed by a button
            Enter(new() { Arrangement = Arrangement.Row });
            Enter(new() { Arrangement = Arrangement.Row });
            AddBox(50);
            AddBox(0, style: new() { Width = new Sizing(Grows: true, Largest: 100) });
            Layout.Leave();
            AddBox(40);
            Layout.Leave();

            // The same row, followed by a field that takes the rest
            Enter(new() { Arrangement = Arrangement.Row });
            Enter(new() { Arrangement = Arrangement.Row });
            AddBox(50);
            AddBox(0, style: new() { Width = new Sizing(Grows: true, Largest: 100) });
            Layout.Leave();
            AddBox(0, style: new() { Width = Sizing.Grow });
            Layout.Leave();

            // A column with a list, followed by a button
            Enter(default);
            AddBox(30, 0, style: new() { Height = new Sizing(Grows: true, Largest: 70) });
            Layout.Leave();
            AddBox(30);
            Layout.Calculate(new Size(600, 500));

            await Assert.That(GetWidths()).IsEqualTo("50 100 40 50 100 450 30 30");
            await Assert.That(GetCorners()).IsEqualTo("0,0 50,0 150,0 0,10 50,10 150,10 0,20 0,90");
        }

        [Test]
        [Arguments(200, "0,0 60,0 120,0 0,20", "50 50 50 5")]
        [Arguments(169, "0,0 60,0 0,30 0,40", "50 50 50 5")]
        [Arguments(100, "0,0 0,20 0,50 0,60", "50 50 50 5")]
        // At a width of 30, the content of each wide box has two lines
        [Arguments(30, "0,0 0,30 0,80 0,100", "30 30 30 5")]
        public async Task RowGoesOnInANextLine(int width, string corners, string widths)
        {
            Enter(new() { Arrangement = Arrangement.WrappingRow, Gap = 10 });
            AddBox(50, 10);
            AddBox(50, 20);
            AddBox(50, 10);
            Layout.Leave();
            AddBox(5);
            Layout.Calculate(new Size(width, 300));

            await Assert.That(GetWidths()).IsEqualTo(widths);
            await Assert.That(GetCorners()).IsEqualTo(corners);
        }

        [Test]
        [Arguments(300, "80 200 80 200 30")]
        [Arguments(100, "80 20 80 20 30")]
        [Arguments(60, "40 20 40 20 30")]
        public async Task RowsOfAFormShareTheWidthOfTheirLabels(int width, string expected)
        {
            var label = new LayoutStyle { IsLabel = true };
            var row = new LayoutStyle { Arrangement = Arrangement.Row };
            var field = new LayoutStyle { Width = new Sizing(Grows: true, Smallest: 20, Largest: 200) };

            Enter(new() { Arrangement = Arrangement.Form });
            Enter(row);
            AddBox(35, style: label);
            AddBox(0, style: field);
            Layout.Leave();
            Enter(row);
            AddBox(80, style: label);
            AddBox(0, style: field);
            Layout.Leave();

            // Rows without content or without a label don't affect the others
            Enter(row);
            Layout.Leave();
            Enter(row);
            AddBox(30);
            Layout.Calculate(new Size(width, 100));

            await Assert.That(GetWidths()).IsEqualTo(expected);
            await Assert.That(Boxes[1].Place.X).IsEqualTo(Boxes[3].Place.X);
        }

        [Test]
        public async Task ElementThatIgnoresItsContentNeverChangesItsNeighbours()
        {
            var area = Growing with { IgnoresContent = true };

            Enter(new() { Arrangement = Arrangement.Row });
            Enter(area);
            AddBox(120, 90, smallestWidth: 120);
            AddBox(250, 10);
            Layout.Leave();
            Enter(area);
            AddBox(10);
            Layout.Leave();
            Layout.Leave();
            AddBox(10, 20);
            Layout.Calculate(new Size(200, 70));

            // The content still shrinks as far as it can
            await Assert.That(GetWidths()).IsEqualTo("120 100 10 10");
            await Assert.That(GetCorners()).IsEqualTo("0,0 0,90 100,0 0,50");
            await Assert.That(Boxes[0].Clip).IsEqualTo(new Rectangle(0, 0, 100, 50));
            await Assert.That(Boxes[2].Clip).IsEqualTo(new Rectangle(100, 0, 100, 50));
        }

        [Test]
        [Arguments(150, "50 30 50 20")]
        [Arguments(100, "50 30 0 20")]
        [Arguments(99, "10 15 54 20")]
        [Arguments(45, "10 15 0 20")]
        public async Task CollapsingRowHasNoWidthBetween(int width, string expected)
        {
            Enter(new() { Arrangement = Arrangement.Row });
            Enter(new() { Arrangement = Arrangement.Row, CollapsesX = true });
            AddBox(50, smallestWidth: 10);
            AddBox(30, smallestWidth: 15);
            Layout.Leave();
            AddBox(0, style: Growing);
            AddBox(20, smallestWidth: 20);
            Layout.Calculate(new Size(width, 100));

            await Assert.That(GetWidths()).IsEqualTo(expected);
        }

        [Test]
        [Arguments(78, "20 30 20 True True True")]
        [Arguments(77, "20 53 0 True True False")]
        [Arguments(24, "20 0 0 True False False")]
        [Arguments(5, "20 0 0 True False False")]
        public async Task NarrowRowHidesChildrenInTheirOrder(int width, string expected)
        {
            Enter(new() { Arrangement = Arrangement.Row, Width = Sizing.Fixed(width), Gap = 4 });
            AddBox(20, 24, smallestWidth: 20);
            AddBox(60, smallestWidth: 30, style: new() { Width = Sizing.Grow, HideOrder = 2 });
            AddBox(20, 40, smallestWidth: 20, style: new() { HideOrder = 1 });
            Layout.Leave();
            AddBox(1);
            Layout.Calculate(new Size(500, 100));

            var isShown = Boxes[..3].Select(static box => !box.IsHidden);
            await Assert.That($"{string.Join(' ', Boxes[..3].Select(static box => box.Place.Width))} {string.Join(' ', isShown)}").IsEqualTo(expected);

            // The hidden box still counts for the height
            await Assert.That(Boxes[3].Place.Y).IsEqualTo(40);
        }

        /// <summary>Lays out a screen with every kind of container at shrinking window widths.</summary>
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
                Layout.Begin(new Scale(scale));
                Boxes.Clear();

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
                    Layout.Leave();
                }

                Layout.Leave();
                AddBox(400, 14, smallestWidth: 35);
                Layout.Leave();

                Enter(new() { Width = Sizing.Grow, Height = Sizing.Grow, ClipsX = true }, view);
                Enter(new() { Arrangement = Arrangement.WrappingRow, Gap = 2, Padding = new Edges(1) }, toolbar);

                for (var i = 0; i < 8; i++)
                {
                    AddBox(30 + 9 * i, 20, smallestWidth: 25);
                }

                Layout.Leave();
                AddBox(0, style: Growing);

                Layout.Calculate(new Size(width, 600));

                for (var i = 0; i < Boxes.Count; i++)
                {
                    for (var j = 0; j < i; j++)
                    {
                        var shared = Rectangle.Intersect(Boxes[i].Place, Boxes[j].Place);

                        if (shared.Width > 0 && shared.Height > 0)
                        {
                            problems.Add($"{width}: {Boxes[i].Place} covers {Boxes[j].Place}");
                        }
                    }

                    if (Boxes[i].Place.Width < 0 || Boxes[i].Place.Height < 0 || Boxes[i].Place.Width < Boxes[i].SmallestWidth)
                    {
                        problems.Add($"{width}: {Boxes[i].Place} is too small");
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
