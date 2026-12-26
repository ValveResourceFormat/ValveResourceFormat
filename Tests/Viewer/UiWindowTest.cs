using System.Drawing;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using Source2Viewer.UI.Controls;
using Source2Viewer.UI.Core;
using Source2Viewer.UI.Drawing;
using Source2Viewer.UI.Text;

namespace Tests.Viewer
{
    public class UiWindowTest
    {
        private static readonly Size WindowSize = new(300, 200);

        private readonly Fonts fonts = new();

        private static TestBox AddBox(Ui ui, int width, int height, LayoutStyle style = default, [CallerFilePath] string file = "", [CallerLineNumber] int line = 0)
        {
            var box = ui.Add<TestBox>(Role.Viewport, "Box", file, line, style);
            box.ContentWidth = width;
            box.LineHeight = height;
            return box;
        }

        private static int GetLine([CallerLineNumber] int line = 0) => line;

        [Test]
        public async Task ContainersArrangeTheirControls()
        {
            TestBox? left = null, right = null, wrapped = null, below = null;

            var window = new UiWindow(fonts, ui =>
            {
                using (ui.Row())
                {
                    left = AddBox(ui, 50, 20);
                    ui.Space();
                    right = AddBox(ui, 40, 10);
                }

                using (ui.Row(wraps: true))
                {
                    AddBox(ui, 200, 10);
                    wrapped = AddBox(ui, 150, 10);
                }

                using (ui.Column())
                {
                    AddBox(ui, 10, 15);
                    below = AddBox(ui, 10, 15);
                }
            });

            window.Build(WindowSize, 1, TimeSpan.Zero);

            await Assert.That(left!.Place).IsEqualTo(new Rectangle(0, 0, 50, 20));
            await Assert.That(right!.Place).IsEqualTo(new Rectangle(260, 0, 40, 10));
            await Assert.That(wrapped!.Place).IsEqualTo(new Rectangle(0, 30, 150, 10));
            await Assert.That(below!.Place).IsEqualTo(new Rectangle(0, 55, 10, 15));
        }

        [Test]
        public async Task RowsOfAFormShareTheirLabelColumn()
        {
            TestBox? first = null, second = null;

            var window = new UiWindow(fonts, ui =>
            {
                using (ui.Form())
                {
                    using (ui.Row())
                    {
                        AddBox(ui, 20, 10, new() { IsLabel = true });
                        first = AddBox(ui, 30, 10);
                    }

                    using (ui.Row())
                    {
                        AddBox(ui, 60, 10, new() { IsLabel = true });
                        second = AddBox(ui, 30, 10);
                    }
                }
            });

            window.Build(WindowSize, 1, TimeSpan.Zero);

            await Assert.That(first!.Place).IsEqualTo(new Rectangle(60, 0, 30, 10));
            await Assert.That(second!.Place).IsEqualTo(new Rectangle(60, 10, 30, 10));
        }

        [Test]
        public async Task WidthLimitCountsOnceAndScales()
        {
            TestBox? limited = null, next = null;

            var window = new UiWindow(fonts, ui =>
            {
                ui.NextMaxWidth(40);

                using (ui.Column())
                {
                    limited = AddBox(ui, 90, 10);
                }

                next = AddBox(ui, 90, 10);
            });

            window.Build(WindowSize, 1.5f, TimeSpan.Zero);

            await Assert.That(limited!.Place.Width).IsEqualTo(60);
            await Assert.That(next!.Place.Width).IsEqualTo(90);
        }

        [Test]
        public async Task EnteredControlIsAroundItsChildren()
        {
            TestBox? parent = null, inside = null, behind = null;

            var window = new UiWindow(fonts, ui =>
            {
                parent = AddBox(ui, 0, 0, new() { Padding = new Edges(5) });

                using (ui.Enter(parent))
                {
                    inside = AddBox(ui, 20, 10);
                }

                behind = AddBox(ui, 20, 10);
            });

            window.Build(WindowSize, 1, TimeSpan.Zero);

            await Assert.That(parent!.Place).IsEqualTo(new Rectangle(0, 0, 30, 20));
            await Assert.That(inside!.Place).IsEqualTo(new Rectangle(5, 5, 20, 10));
            await Assert.That(behind!.Place).IsEqualTo(new Rectangle(0, 20, 20, 10));
        }

        [Test]
        public async Task ContainerCutsWhatIsPaintedInside()
        {
            var viewport = new TestViewport { PictureSize = WindowSize };
            var style = new LayoutStyle
            {
                Arrangement = Arrangement.Row,
                Width = Sizing.Fixed(100),
                Height = Sizing.Fixed(50),
                ClipsY = true,
            };

            var window = new UiWindow(fonts, ui =>
            {
                using (ui.Enter(AddBox(ui, 0, 0, style)))
                {
                    AddBox(ui, 30, 80);
                    ui.Viewport("Viewer", viewport);
                }
            });

            window.Build(WindowSize, 1, TimeSpan.Zero);
            var picture = window.DrawList.Rects[^1];

            await Assert.That(picture.Place).IsEqualTo(new Vector4(30, 0, 100, 80));
            await Assert.That(picture.Clip).IsEqualTo(new Vector4(0, 0, 300, 50));
        }

        [Test]
        public async Task ForgottenUsingNamesItsLine()
        {
            var isInside = true;
            var line = 0;
            var isBroken = true;

            var window = new UiWindow(fonts, ui =>
            {
                if (isInside)
                {
                    using (ui.Column())
                    {
                        line = GetLine() + 1;
                        ui.Row();
                    }
                }
                else if (isBroken)
                {
                    line = GetLine() + 1;
                    ui.Row();
                }
            });

            var error = await Assert.That(() => window.Build(WindowSize, 1, TimeSpan.Zero)).Throws<InvalidOperationException>();
            await Assert.That(error!.Message).Contains($"{nameof(UiWindowTest)}.cs:{line} ", StringComparison.Ordinal);

            isInside = false;
            error = await Assert.That(() => window.Build(WindowSize, 1, TimeSpan.Zero)).Throws<InvalidOperationException>();
            await Assert.That(error!.Message).Contains($"{nameof(UiWindowTest)}.cs:{line} ", StringComparison.Ordinal);

            // The next build starts without the scopes that were left open
            isBroken = false;
            window.Build(WindowSize, 1, TimeSpan.Zero);
            await Assert.That(window.DrawList.Size).IsEqualTo(WindowSize);
        }

        [Test]
        public async Task OnlyVisibleControlsArePainted()
        {
            TestBox? shown = null, empty = null, partly = null, outside = null;

            var window = new UiWindow(fonts, ui =>
            {
                shown = AddBox(ui, 10, 150);
                empty = AddBox(ui, 0, 10);
                partly = AddBox(ui, 10, 60);
                outside = AddBox(ui, 10, 10);
            });

            window.Build(WindowSize, 1, TimeSpan.Zero);

            await Assert.That(shown!.DrawCount).IsEqualTo(1);
            await Assert.That(empty!.DrawCount).IsEqualTo(0);
            await Assert.That(partly!.DrawCount).IsEqualTo(1);
            await Assert.That(outside!.DrawCount).IsEqualTo(0);
        }

        [Test]
        public async Task ViewportsShareADrawCallOnlyWithTheSamePicture()
        {
            var first = new TestViewport { PictureSize = new Size(100, 50) };
            var second = new TestViewport { PictureSize = new Size(500, 500) };
            var empty = new TestViewport();

            var window = new UiWindow(fonts, ui =>
            {
                using (ui.Row())
                {
                    ui.Viewport("First", first);
                    ui.Viewport("Same", first);
                    ui.Viewport("Empty", empty);
                    ui.Viewport("Second", second);
                }
            });

            window.Build(new Size(400, 200), 1, TimeSpan.Zero);
            var drawList = window.DrawList;
            var rects = drawList.Rects.ToArray();
            var batches = drawList.Batches.ToArray();
            var viewports = drawList.Viewports.ToArray();

            // The background is in the batch of the first picture
            await Assert.That(batches.SequenceEqual([new DrawBatch(0, 3, first), new DrawBatch(3, 1, second)])).IsTrue();
            await Assert.That(string.Join(' ', rects.Select(rect => rect.Texture))).IsEqualTo("None Picture Picture Picture");

            // A small picture is not stretched, and a large one is cut
            await Assert.That(rects[2].Place).IsEqualTo(new Vector4(100, 0, 200, 50));
            await Assert.That(rects[3].Place).IsEqualTo(new Vector4(300, 0, 400, 200));

            await Assert.That(string.Join(' ', viewports.Select(viewport => viewport.Place.X))).IsEqualTo("0 100 200 300");
            await Assert.That(viewports.All(viewport => viewport.Place.Size == new Size(100, 200))).IsTrue();
        }

        [Test]
        public async Task PainterScalesAndMultipliesWithAlpha()
        {
            var drawList = new DrawList();
            var painter = new Painter(drawList, fonts);

            painter.Begin(WindowSize, new Scale(1.5f));
            painter.Box(new Rectangle(10, 20, 30, 40), Color.FromArgb(128, 255, 100, 0), radius: 5);
            painter.Border(new Rectangle(10, 20, 30, 40), Color.White);
            painter.Box(new Rectangle(10, 20, 3, 40), Color.White, radius: 5);
            painter.Box(new Rectangle(300, 0, 30, 40), Color.White);
            var rects = drawList.Rects.ToArray();

            await Assert.That(rects.Length).IsEqualTo(3);
            await Assert.That(rects[0].Place).IsEqualTo(new Vector4(10, 20, 40, 60));
            await Assert.That(rects[0].Clip).IsEqualTo(new Vector4(0, 0, 300, 200));
            await Assert.That(rects[0].TopLeftColor).IsEqualTo(0x80003280u);
            await Assert.That(rects[0].Radii).IsEqualTo(new Vector4(8));
            await Assert.That(rects[0].LineWidth).IsEqualTo(0);
            await Assert.That(rects[1].LineWidth).IsEqualTo(2);

            // The ends of a narrow box are half circles
            await Assert.That(rects[2].Radii).IsEqualTo(new Vector4(1.5f));
        }

        [Test]
        public async Task OldBuildIsUsedUntilItIsTooOld()
        {
            var second = TimeSpan.FromSeconds(1);
            var viewport = new TestViewport();
            var window = new UiWindow(fonts, ui =>
            {
                ui.WakeAt(ui.Time + 3 * second);
                ui.WakeAt(ui.Time + 2 * second);
                ui.WakeAt(ui.Time + 4 * second);
                ui.Viewport("Viewer", viewport);
            });

            var beforeTheFirst = window.NeedsBuild(WindowSize, 1, second);
            window.Build(WindowSize, 1, second);
            var afterwards = window.NeedsBuild(WindowSize, 1, 2 * second);
            var whenItIsTime = window.NeedsBuild(WindowSize, 1, 3 * second);
            var otherSize = window.NeedsBuild(WindowSize + new Size(1, 0), 1, second);
            var otherScale = window.NeedsBuild(WindowSize, 1.5f, second);

            viewport.PictureSize = WindowSize;
            var firstPicture = window.NeedsBuild(WindowSize, 1, second);
            window.Build(WindowSize, 1, second);
            var samePicture = window.NeedsBuild(WindowSize, 1, second);
            viewport.PictureSize = Size.Empty;
            var hiddenPicture = window.NeedsBuild(WindowSize, 1, second);

            await Assert.That(beforeTheFirst).IsTrue();
            await Assert.That(window.WakeTime).IsEqualTo(3 * second);
            await Assert.That(afterwards).IsFalse();
            await Assert.That(whenItIsTime).IsTrue();
            await Assert.That(otherSize).IsTrue();
            await Assert.That(otherScale).IsTrue();
            await Assert.That(firstPicture).IsTrue();
            await Assert.That(samePicture).IsFalse();
            await Assert.That(hiddenPicture).IsTrue();
        }

        [Test]
        public void RepeatedBuildAllocatesNothing()
        {
            var viewport = new TestViewport { PictureSize = WindowSize };
            var page = new Page();
            var items = Enumerable.Range(0, 50).Select(number => $"Item {number}").ToArray();

            var window = new UiWindow(fonts, ui =>
            {
                ui.TitleBar(40, new Rectangle(0, 0, 10, 10), new Rectangle(10, 0, 10, 10), new Rectangle(20, 0, 10, 10));

                using (ui.Page(page))
                using (ui.Row(wraps: true))
                {
                    foreach (var item in items)
                    {
                        using (ui.Item(item))
                        using (ui.Form())
                        using (ui.Row())
                        {
                            AddBox(ui, 20, 10, new() { IsLabel = true });
                            AddBox(ui, 30, 10, new() { Width = Sizing.Grow });
                        }
                    }
                }

                ui.Viewport("Viewer", viewport);
            });

            RepeatedFrame.AllocatesNothing(() =>
            {
                window.Build(WindowSize, 1, TimeSpan.Zero);
                window.Build(new Size(120, 90), 2, TimeSpan.Zero);
            });
        }
    }
}
