using System.Drawing;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;

namespace Tests.Viewer
{
    /// <summary>Tests of the picture while a group opens or closes.</summary>
    public sealed class GroupMotionTest : IDisposable
    {
        private const int WindowHeight = 600;

        /// <summary>Control of a fixed height that remembers where it was painted.</summary>
        private sealed class Mark : Control
        {
            public int Height { get; set; }

            /// <summary>Visible place in the last picture, or empty.</summary>
            public Rectangle Painted { get; set; }

            public override Measurement Measure(int width) => new(50, Height);

            public override void Draw(Painter painter) => Painted = Rectangle.Intersect(Place, Clip);
        }

        private readonly TestPlatform Platform = new();
        private readonly TestApp TestApp;
        private TimeSpan Time = TimeSpan.FromSeconds(100);

        public GroupMotionTest()
        {
            Platform.InputSettings = Platform.InputSettings with { RunsTransitions = true };
            TestApp = new TestApp(Platform, new Size(300, WindowHeight));
        }

        public void Dispose() => TestApp.Dispose();

        private static void AddMark(Ui ui, string name, int height, [CallerLineNumber] int line = 0)
        {
            var mark = ui.Add<Mark>(Role.Icon, name, nameof(GroupMotionTest), line);
            mark.Height = height;
            mark.Painted = Rectangle.Empty;
        }

        /// <summary>Shows an area with a nested group in a group, and controls above and below.</summary>
        /// <param name="height">Height of the control above, in pixels.</param>
        private void Show(int height)
        {
            TestApp.App.Windows[0].BuildContent = ui =>
            {
                using (ui.Scroll("Area"))
                {
                    AddMark(ui, "Above", height);

                    using (ui.Group("Outer"))
                    {
                        AddMark(ui, "Before", 20);

                        using (ui.Group("Inner"))
                        {
                            AddMark(ui, "Inside", 200);
                        }
                    }

                    AddMark(ui, "Below", 50);
                }
            };

            Run(0);
        }

        private void Run(int milliseconds)
        {
            Time += TimeSpan.FromMilliseconds(milliseconds);
            TestApp.RunFrame(Time);
        }

        private Mark Find(string name) => (Mark)TestApp.Find(name);

        private void Act(string name, ControlAction action)
            => TestApp.Content.Act(TestApp.Content.Describe().Find(entry => entry.Name == name)!, action);

        [Test]
        [Arguments("Outer")]
        [Arguments("Inner")]
        public async Task ControlsBelowMoveWithTheHeightAndTheStateChangesAtOnce(string group)
        {
            Show(height: 20);
            var below = Find("Below");
            var inside = Find("Inside");
            var openTop = below.Place.Top;

            Act(group, ControlAction.Collapse);
            Run(10);

            // Automation and the keyboard already see the folded group, and the picture still shows a part
            await Assert.That(inside.IsHidden).IsTrue();
            await Assert.That(below.Place.Top).IsLessThan(openTop);
            await Assert.That(inside.Painted.Height).IsGreaterThan(0);

            Run(200);
            await Assert.That(inside.Painted.IsEmpty).IsTrue();

            var foldedTop = below.Painted.Top;
            Act(group, ControlAction.Expand);
            Run(0);
            var tops = new List<int> { below.Painted.Top };

            for (var i = 0; i < 14; i++)
            {
                Run(10);
                tops.Add(below.Painted.Top);
            }

            await Assert.That(tops[0]).IsEqualTo(foldedTop);
            await Assert.That(tops).IsInOrder();
            await Assert.That(tops[^1]).IsEqualTo(openTop);
        }

        [Test]
        public async Task ScrolledEndMovesDownAndComesBackAfterASecondPress()
        {
            Show(height: 1000);
            Act("Below", ControlAction.ScrollIntoView);
            Run(0);
            Run(1000);
            var above = Find("Above");
            var before = above.Place.Bottom;

            Act("Outer", ControlAction.Press);
            Run(0);
            var firstEnd = Find("Below").Painted.Bottom;
            Run(30);
            var middle = above.Painted.Bottom;
            Act("Outer", ControlAction.Press);
            Run(0);
            var turned = above.Painted.Bottom;
            Run(200);

            await Assert.That(firstEnd).IsEqualTo(WindowHeight);
            await Assert.That(middle).IsGreaterThan(before);
            await Assert.That(turned).IsEqualTo(middle);
            await Assert.That(above.Place.Bottom).IsEqualTo(before);
        }

        [Test]
        public async Task FieldTakesAPressBeforeThePictureShowsIt()
        {
            var text = "";

            TestApp.App.Windows[0].BuildContent = ui =>
            {
                using (ui.Scroll("Area"))
                {
                    using (ui.Group("Group"))
                    {
                        AddMark(ui, "Inside", 2 * WindowHeight);
                    }

                    ui.TextField("Field", ref text);
                }
            };

            Run(0);
            Act("Group", ControlAction.Collapse);
            Run(0);
            TestApp.Input.Click(TestApp.Find("Field"));
            TestApp.Input.TypeText("ab");
            Run(0);

            await Assert.That(text).IsEqualTo("ab");
        }

        [Test]
        public async Task GroupWithoutControlsIsHidden()
        {
            TestApp.App.Windows[0].BuildContent = ui =>
            {
                using (ui.Group("Outer"))
                using (ui.Group("Inner"))
                {
                }

                AddMark(ui, "Below", 50);
            };

            Run(0);
            await Assert.That(TestApp.Find("Outer").IsHidden).IsTrue();
            await Assert.That(Find("Below").Place.Top).IsEqualTo(0);
        }
    }
}
