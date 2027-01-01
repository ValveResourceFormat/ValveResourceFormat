#if DEBUG
using System.Drawing;
using System.Threading.Tasks;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.App.Shell;
using ValveResourceFormat.UI.Core;
using ValveResourceFormat.UI.Text;

namespace Tests.Viewer
{
    public class GalleryTest
    {
        private static readonly Size Wide = new(1100, 800);
        private static readonly Size Narrow = new(GalleryView.SmallestPageWidth, 300);

        [Test]
        [Arguments(1f)]
        [Arguments(1.5f)]
        public async Task EveryPageFitsAndAllocatesNothing(float scale)
        {
            using var testApp = new TestApp(new TestPlatform(), new Size(800, 600));
            var tab = testApp.CreateTab("Gallery", static (tab, _) => Task.FromResult<View>(new TestView(tab)));
            var fonts = new Fonts();
            var mistakes = new List<string>();

            var wide = (Wide * scale).ToSize();
            var narrow = (Narrow * scale).ToSize();

            using var queue = new TestTextQueue(fonts);

            foreach (var page in new GalleryPages(tab).All)
            {
                var window = new UiWindow(fonts, ui => ui.BuildPage(page.Page));
                CheckLayout(window, page.Title, queue, wide, scale, mistakes);
                CheckLayout(window, page.Title, queue, narrow, scale, mistakes);

                // Each width wraps and cuts the texts elsewhere
                RepeatedFrame.AllocatesNothing(() =>
                {
                    window.Build(wide, scale, TimeSpan.Zero);
                    window.Build(narrow, scale, TimeSpan.Zero);
                }, page.Title);
            }

            await Assert.That(mistakes).IsEmpty();
        }

        private static void CheckLayout(UiWindow window, string title, TestTextQueue queue, Size size, float scale, List<string> mistakes)
        {
            queue.BuildUntilComplete(window, size, scale);

            var findings = window.CheckLayout();
            LayoutFinding[] found = [.. findings.Unnamed, .. findings.ReachingOut, .. findings.Unreadable];

            foreach (var finding in found)
            {
                mistakes.Add($"{title} at {size}: {finding}");
            }
        }
    }
}
#endif
