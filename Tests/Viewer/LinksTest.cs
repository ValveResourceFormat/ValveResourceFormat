using System.ComponentModel;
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
        /// <returns>Errors in the log.</returns>
        private string Open(string url)
        {
            using var app = new TestApp(Platform, new Size(765, 464));
            var first = Log.Count;

            app.App.UiQueue.Post(_ => Links.OpenUrl(app.App, url), null);
            app.RunFrame();

            while (!app.App.Jobs.IsIdle)
            {
                app.App.UiQueue.Sleep();
                app.RunFrame();
            }

            return string.Join('\n', Log.ReadFrom(first).Where(static line => line.Component == nameof(Links)).Select(static line => $"{line.Category} {line.Message}"));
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
            var errors = Open(address);

            await Assert.That(errors).IsEqualTo($"ERROR Refusing to open \"{address}\".");
            await Assert.That(Platform.OpenedUrls).IsEmpty();
        }

        [Test]
        public async Task AddressIsOpenedInNormalizedForm()
        {
            var errors = Open("HTTPS://Example.com/a b");

            await Assert.That(errors).IsEmpty();
            await Assert.That(string.Join(' ', Platform.OpenedUrls)).IsEqualTo("https://example.com/a%20b");
        }

        [Test]
        public async Task FailureIsOnlyLogged()
        {
            Platform.OpenUrlError = new Win32Exception("No browser");

            await Assert.That(Open("https://example.com")).IsEqualTo("ERROR Failed to open \"https://example.com\": No browser");
        }
    }
}
