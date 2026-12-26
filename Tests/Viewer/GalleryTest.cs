#if DEBUG
using System.Drawing;
using System.Threading.Tasks;
using ValveResourceFormat.App.Shell;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Text;

namespace Tests.Viewer
{
    public class GalleryTest
    {
        [Test]
        public async Task SwitchIsTakenOutOfTheArguments()
        {
            string[] args = ["a.txt", "--gallery", "b.txt"];
            var isFirst = GalleryView.TakeSwitch(ref args);
            var isSecond = GalleryView.TakeSwitch(ref args);

            await Assert.That(isFirst).IsTrue();
            await Assert.That(isSecond).IsFalse();
            await Assert.That(string.Join(' ', args)).IsEqualTo("a.txt b.txt");
        }

        [Test]
        public void RepeatedFrameAllocatesNothing()
        {
            var fonts = new Fonts();
            var window = new UiWindow(fonts, Gallery.Build);
            var wide = new Size(765, 464);
            var narrow = new Size(300, 464);

            using var queue = new TestTextQueue(fonts);

            // Each width cuts the texts elsewhere, which needs glyphs at other pixel offsets
            queue.BuildUntilComplete(window, narrow);
            queue.BuildUntilComplete(window, wide);

            RepeatedFrame.AllocatesNothing(() =>
            {
                window.Build(wide, 1, TimeSpan.Zero);
                window.Build(narrow, 1, TimeSpan.Zero);
            });
        }
    }
}
#endif
