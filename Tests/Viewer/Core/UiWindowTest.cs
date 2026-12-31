using System.Drawing;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using ValveResourceFormat.UI.Controls;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Drawing;
using ValveResourceFormat.UI.Text;

namespace Tests.Viewer
{
    public class UiWindowTest
    {
        private static readonly Size WindowSize = new(300, 200);

        private readonly Fonts Fonts = new();

        private static int GetLine([CallerLineNumber] int line = 0) => line;

        [Test]
        public async Task ForgottenUsingNamesItsLine()
        {
            var isInside = true;
            var line = 0;
            var isBroken = true;

            var window = new UiWindow(Fonts, ui =>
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
        public async Task ViewportsShareADrawCallOnlyWithTheSamePicture()
        {
            var first = new TestViewport { PictureSize = new Size(100, 50) };
            var second = new TestViewport { PictureSize = new Size(500, 500) };
            var empty = new TestViewport();

            var window = new UiWindow(Fonts, ui =>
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

            await Assert.That(viewports.Select(viewport => viewport.Place.X).SequenceEqual([0, 100, 200, 300])).IsTrue();
            await Assert.That(viewports.All(viewport => viewport.Place.Size == new Size(100, 200))).IsTrue();
        }
    }
}
