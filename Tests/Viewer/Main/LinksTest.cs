using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using ValveResourceFormat.App.Main;
using ValveResourceFormat.UI.Base;

namespace Tests.Viewer
{
    // Other tests write to the log too
    [NotInParallel(nameof(Log))]
    public class LinksTest
    {
        private readonly TestPlatform Platform = new();

        /// <summary>Opens an address, and waits until that has ended.</summary>
        /// <returns>Categories of the lines in the log.</returns>
        private Log.Category[] Open(string url)
        {
            using var app = new TestApp(Platform, new Size(765, 464));
            var first = Log.Count;

            app.Run(() => Links.OpenUrl(app.App, url));
            app.RunUntil(() => app.App.Jobs.IsIdle);

            return [.. Log.ReadFrom(first).Where(static line => line.Component == nameof(Links)).Select(static line => line.Category)];
        }

        [Test]
        [Arguments("http://example.com")]
        [Arguments("file:///C:/Windows/notepad.exe")]
        [Arguments("C:/Windows/notepad.exe")]
        [Arguments("steam://run/730")]
        [Arguments("example.com")]
        [Arguments("")]
        public async Task OnlyCompleteHttpsAddressesAreOpened(string address)
        {
            var logged = Open(address);

            await Assert.That(logged.Single()).IsEqualTo(Log.Category.ERROR);
            await Assert.That(Platform.OpenedUrls).IsEmpty();
        }
    }
}
